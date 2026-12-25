#!/usr/bin/env python3
"""Read-only PE analysis helpers for deriving Edge patch signatures.

This file is a development/maintenance tool only; it is not part of the
patcher runtime. It requires pefile, numpy and capstone.
"""
from __future__ import annotations

import argparse
import bisect
import re
import struct
import sys
from dataclasses import dataclass
from pathlib import Path

import capstone
import numpy as np
import pefile


@dataclass
class Section:
    name: str
    va: int
    vsize: int
    raw: int
    rsize: int


class PeFile:
    def __init__(self, path: str) -> None:
        self.path = Path(path)
        self.data = self.path.read_bytes()
        self.pe = pefile.PE(data=self.data, fast_load=True)
        self.image_base = self.pe.OPTIONAL_HEADER.ImageBase
        self.sections = [
            Section(
                name=s.Name.rstrip(b"\x00").decode("ascii", "replace"),
                va=s.VirtualAddress,
                vsize=s.Misc_VirtualSize,
                raw=s.PointerToRawData,
                rsize=s.SizeOfRawData,
            )
            for s in self.pe.sections
        ]
        self.text = next(s for s in self.sections if s.name == ".text")
        self.rdata = next((s for s in self.sections if s.name == ".rdata"), None)
        self.pdata = next((s for s in self.sections if s.name == ".pdata"), None)
        self._ranges: list[tuple[int, int, int]] | None = None

    def section(self, name: str) -> Section:
        return next(s for s in self.sections if s.name == name)

    def off_to_rva(self, off: int) -> int:
        for s in self.sections:
            if s.raw <= off < s.raw + s.rsize:
                return s.va + (off - s.raw)
        raise ValueError(f"file offset 0x{off:x} not in a section")

    def rva_to_off(self, rva: int) -> int:
        for s in self.sections:
            if s.va <= rva < s.va + max(s.vsize, s.rsize):
                return s.raw + (rva - s.va)
        raise ValueError(f"RVA 0x{rva:x} not in a section")

    def bytes_at_rva(self, rva: int, size: int) -> bytes:
        return self.data[self.rva_to_off(rva): self.rva_to_off(rva) + size]

    def section_bytes(self, name: str) -> bytes:
        s = self.section(name)
        return self.data[s.raw:s.raw + s.rsize]

    def load_pdata(self) -> list[tuple[int, int, int]]:
        if self._ranges is not None:
            return self._ranges
        if not self.pdata:
            self._ranges = []
            return self._ranges
        raw = self.data[self.pdata.raw:self.pdata.raw + self.pdata.rsize]
        ranges = []
        for i in range(0, len(raw) - 11, 12):
            begin, end, unwind = struct.unpack_from("<III", raw, i)
            if begin == 0 and end == 0:
                continue
            ranges.append((begin, end, unwind))
        ranges.sort()
        self._ranges = ranges
        return ranges

    def function_bounds(self, rva: int) -> tuple[int, int] | None:
        ranges = self.load_pdata()
        keys = [r[0] for r in ranges]
        idx = bisect.bisect_right(keys, rva) - 1
        if idx < 0:
            return None
        begin, end, _ = ranges[idx]
        return (begin, end) if begin <= rva < end else None

    def rip_xrefs(self, target_rva: int, chunk_size: int = 16 * 1024 * 1024) -> list[int]:
        """Return RVAs of instructions referencing target_rva via RIP-relative operand."""
        s = self.text
        text = self.section_bytes(".text")
        n = len(text)
        hits: list[int] = []
        step = chunk_size - 3
        for start in range(0, n, step):
            end = min(n, start + chunk_size)
            if end - start < 4:
                break
            a = np.frombuffer(text, dtype=np.uint8, count=end - start, offset=start)
            b0 = a[:-3].astype(np.int64)
            vals = (
                b0
                | (a[1:-2].astype(np.int64) << 8)
                | (a[2:-1].astype(np.int64) << 16)
                | (a[3:].astype(np.int64) << 24)
            )
            vals = np.where(vals >= 0x80000000, vals - 0x100000000, vals)
            pos = start + np.arange(len(vals), dtype=np.int64)
            targets = (s.va + pos + 4 + vals) & 0xFFFFFFFF
            idx = np.nonzero(targets == target_rva)[0]
            for j in idx:
                disp_off = int(pos[j])
                rva = self._find_rip_insn_rva(s.va + disp_off + 4, target_rva)
                if rva is not None:
                    hits.append(rva)
        return sorted(set(hits))

    def _find_rip_insn_rva(self, end_rva: int, target_rva: int) -> int | None:
        md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
        md.detail = True
        for size in range(1, 16):
            start_rva = end_rva - size
            try:
                code = self.bytes_at_rva(start_rva, size)
            except ValueError:
                continue
            insns = list(md.disasm(code, start_rva))
            if len(insns) != 1 or insns[0].address + insns[0].size != end_rva:
                continue
            for op in insns[0].operands:
                if op.type == capstone.x86.X86_OP_MEM and op.mem.base == capstone.x86.X86_REG_RIP:
                    if (insns[0].address + insns[0].size + op.mem.disp) & 0xFFFFFFFF == target_rva:
                        return start_rva
        return None


def fmt_insn(insn: capstone.CsInsn) -> str:
    raw = bytes(insn.bytes).hex(" ").upper()
    return f"{insn.address:08X}  {raw:<32}  {insn.mnemonic:<8} {insn.op_str}"


def disasm_range(pe: PeFile, start: int, end: int) -> None:
    md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
    md.detail = True
    for insn in md.disasm(pe.bytes_at_rva(start, end - start), start):
        print(fmt_insn(insn))


def cmd_xrefs(pe: PeFile, rva: int, window: int) -> None:
    xrefs = pe.rip_xrefs(rva)
    print(f"xrefs to RVA 0x{rva:08X}: {len(xrefs)}")
    for x in xrefs:
        bounds = pe.function_bounds(x)
        print(f"\nref RVA 0x{x:08X} file 0x{pe.rva_to_off(x):X} function {bounds}")
        if bounds and bounds[1] - bounds[0] <= 0x800:
            disasm_range(pe, bounds[0], bounds[1])
        else:
            disasm_range(pe, max(x - window, pe.text.va), min(x + window, pe.text.va + pe.text.vsize))


def cmd_func(pe: PeFile, rva: int) -> None:
    bounds = pe.function_bounds(rva)
    print(f"function bounds for 0x{rva:08X}: {bounds}")
    if not bounds:
        return
    print(f"RVA 0x{bounds[0]:08X}-0x{bounds[1]:08X} file 0x{pe.rva_to_off(bounds[0]):X}")
    disasm_range(pe, bounds[0], bounds[1])


def compile_pattern(spec: str) -> re.Pattern[bytes]:
    tokens = spec.split()
    parts = []
    for tok in tokens:
        if tok in ("?", "??", "**"):
            parts.append(b".")
        else:
            if len(tok) != 2:
                raise ValueError(f"bad token {tok!r}")
            parts.append(re.escape(bytes([int(tok, 16)])))
    return re.compile(b"".join(parts), re.DOTALL)


def cmd_pattern(pe: PeFile, spec: str) -> None:
    rx = compile_pattern(spec)
    data = pe.section_bytes(".text")
    hits = [m.start() for m in rx.finditer(data)]
    print(f"pattern hits in .text: {len(hits)}")
    for off in hits:
        rva = pe.text.va + off
        bounds = pe.function_bounds(rva)
        print(f"  file 0x{pe.text.raw + off:X} RVA 0x{rva:08X} function {bounds}")
        lo = max(pe.text.va, rva - 24)
        hi = min(pe.text.va + pe.text.vsize, rva + 48)
        # Show raw bytes; instruction decoding requires an aligned start.
        print("    bytes:", pe.bytes_at_rva(lo, hi - lo).hex(" ").upper())


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("dll")
    sub = ap.add_subparsers(dest="cmd", required=True)
    x = sub.add_parser("xrefs")
    x.add_argument("rva", type=lambda s: int(s, 0))
    x.add_argument("--window", type=lambda s: int(s, 0), default=0x80)
    f = sub.add_parser("func")
    f.add_argument("rva", type=lambda s: int(s, 0))
    p = sub.add_parser("pattern")
    p.add_argument("spec")
    args = ap.parse_args()

    pe = PeFile(args.dll)
    if args.cmd == "xrefs":
        cmd_xrefs(pe, args.rva, args.window)
    elif args.cmd == "func":
        cmd_func(pe, args.rva)
    elif args.cmd == "pattern":
        cmd_pattern(pe, args.spec)
    return 0


if __name__ == "__main__":
    sys.exit(main())
