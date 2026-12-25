# Edge 151.0.4129.93 补丁分析

目标文件：

```text
C:\Program Files (x86)\Microsoft\Edge\Application\151.0.4129.93\msedge.dll
```

- 架构：PE32+ x86-64
- 大小：342,046,536 字节
- 原始 SHA-256：`2de1091cc0ba4ccd44ca34676568b217ab2019f3f91d5c744f8d86cd1fe85bb7`
- 修补后 SHA-256：`2d6aac20004cfad619c78b3084b9b09d0b8837386a36f175ff50f3bd7bfbdfdc`
- 节映射：`.text` 文件偏移 `0x600`、RVA `0x1000`、大小 `0x108F7000`，因此 `.text` 中 `RVA = 文件偏移 + 0xA00`。

以下地址均以 `151.0.4129.93` 为准。实际规则使用带通配符的特征码并在 `.text` 中要求唯一命中，地址仅用于审计和复现。

## 规则总览

| 规则 ID | 匹配 RVA | 文件偏移 | 改动位置（RVA） | 修改 |
| --- | ---: | ---: | --- | --- |
| `devmode-getter` | `0x02A0138F` | `0x02A0098F` | `0x02A0138F` | `56 48 83 EC 20 89` → `B8 01 00 00 00 C3` |
| `devmode-toggle` | `0x0F86A814` | `0x0F869E14` | `0x0F86A81F` | `8A 54 24 38` → `31 D2 FF C2` |
| `devmode-ui` | `0x0F7D8EDE` | `0x0F7D84DE` | `0x0F7D8EE6` | `44 8A 47 02` → `41 B0 01 90` |
| `devmode-load-unpacked` | `0x0F86B818` | `0x0F86AE18` | `0x0F86B822` | `75 24` → `EB 24` |
| `devmode-warning` | `0x0F772020` | `0x0F771620` | `0x0F772036`、`0x0F772043` | `04` → `FF`；`08` → `FF` |
| `install-verifier-store-trust` | `0x04F7360D` | `0x04F72C0D` | `0x04F7361B` | `75 25` → `EB 25` |
| `crx-signature-accept` | `0x0B0C0584` | `0x0B0BFB84` | `0x0B0C05A8` | `0F 84 FA 00 00 00` → 6×`90` |

> 注：表中 `.text` 文件偏移均按 `文件偏移 = RVA - 0xA00` 计算。

## 逐项说明

### 1. `devmode-getter`

函数 `0x02A0138F` 是 `extensions::GetCurrentDeveloperMode(int)` 的实现：它进入全局 `std::map<int,bool>`（`0x139161E0` 附近的 `NoDestructor` 单例），按 context id 查找并返回当前开发者模式。

补丁把入口改为：

```asm
mov eax, 1
ret
```

这样所有通过 `GetCurrentDeveloperMode` 进行的功能门（扩展 API、开发者功能）都恒为开启，无论偏好实际值或调用时机。

### 2. `devmode-toggle`

`0x0F86A814` 位于 `DeveloperPrivateUpdateProfileConfigurationFunction` 的调用路径：它在 `0x0F86A81F` 把布尔参数装入 `dl`，随后调用 `SetDeveloperModeForProfile(Profile*, bool)`。`SetDeveloperModeForProfile` 会写 `extensions.ui.developer_mode`、更新内存态、通知 renderer 和 user scripts。

补丁将该处改为：

```asm
xor edx, edx
inc edx
```

强制传入 `true`。因此在 `edge://extensions` 里关闭开关时，实际仍写回 `true`；配合 `devmode-getter` 与 `devmode-ui`，用户无法真正关闭开发者模式。

### 3. `devmode-ui`

`0x0F7D8EDE` 是 `ProfileInfo` 序列化函数中 `inDeveloperMode` 字段的写入点。原指令读取结构体偏移 `+2` 的布尔值；补丁改为：

```asm
mov r8b, 1
nop
```

使 `developerPrivate.getProfileConfiguration` 始终向扩展页返回 `inDeveloperMode: true`。

### 4. `devmode-load-unpacked`

`0x0F86B818` 是 `DeveloperPrivateLoadUnpackedFunction::Run` 的守卫：读取 `extensions.ui.developer_mode` 后，`test al, al; jne` 失败时构造 "Must be in developer mode to load unpacked extensions." 错误。

补丁把 `75 24` 改为 `EB 24`，无论偏好值如何都走允许路径。

### 5. `devmode-warning`

目标函数：

```text
RVA 0x0F772020, 0x2D bytes
```

源码语义对应 `DevModeBubbleDelegate::ShouldIncludeExtension`：

```asm
call [enum query]        ; result 4 => include
mov ecx, eax
mov al, 1
cmp ecx, 4
je  return_true
mov rcx, rsi
call [enum query]        ; result 8 => include
cmp eax, 8
sete al
return:
...
```

在 `+0x16` 把 `04` 改为 `FF`、`+0x23` 把 `08` 改为 `FF`，两个比较都不会成立，函数恒返回 `false`，启动时不再把开发者模式扩展加入“停用”提示。

`cmd eax, 0xFF` 实际是 `cmp eax, -1`（`83 /7` 符号扩展），不会等于任何正常枚举值，效果符合公开的 Edge 151 规则（见 `THIRD_PARTY_NOTICES.md`）。规则中同时提供原始（`04/08`）和已修补（`FF/FF`）两种特征，便于在修改前后唯一识别函数。

### 6. `install-verifier-store-trust`

`0x04F7360D` 位于 `InstallVerifier::MustRemainDisabled` 的 inlined `from_webstore` 判定路径：

```asm
mov rdx, [rbx+0x10]
mov rcx, rdi
call IsFromStore            ; 0x2CCAE54，内部测试 ext+0x254 的 bit 3
test al, al
jne trusted_path            ; 0x4F73642
call ShouldEnforce
...
```

补丁 `75 25` → `EB 25`，让所有扩展都走“来自受信任商店”的分支，跳过 `DISABLE_NOT_VERIFIED` 的设置。`IsFromStore` 本身未修改，避免影响内容校验等其它调用方。

### 7. `crx-signature-accept`

`0x0B0C0584` 位于 `crx_file::Verify` / `VerifyCrx3` 的签名校验后处理路径：

```asm
lea rcx, [rsp+0xc0]
lea rdx, [rsp+0x338]
lea r8,  [rsp+0x1c0]
call ReadHashAndVerifyArchive   ; 返回 true 表示所有 verifier Finish 成功
mov ebp, 7                      ; ERROR_SIGNATURE_VERIFICATION_FAILED
test al, al
je error_exit                   ; 0x0B0C06A8
... 保留 public_key / crx_id / compressed_verified_contents 输出 ...
```

补丁将 `je error_exit` 的 6 字节替换为 NOP，使 `ReadHashAndVerifyArchive` 返回 false（签名不匹配、损坏、空签名等）时仍继续执行成功分支。公钥与扩展 ID 的解析在 `Finish` 之前完成，因此仍能正常生成扩展 ID。

边界：

- CRX3 头部必须能解析，公钥/proof 结构必须存在；若完全没有公钥导致扩展 ID 无法推导，仍会失败。
- `crx_file::Verify` 同时被组件更新等路径复用；本补丁会放宽该 DLL 内共享的 CRX 校验实现。此影响已在 README 和 UI 确认框中提示。

## 多版本规则

内置规则只覆盖 `151.x`（`151.0.0.0`–`151.999.999.999`），已实测构建为 `151.0.4129.93`。跨点版本依赖：

1. 特征码在 `.text` 中唯一命中；
2. 命中位置的原始/补丁字节与规则完全一致；
3. 所有规则同时通过，任一失败整体拒绝。

`rules.local.json`（放在 EXE 同目录）可使用相同 schema 追加或覆盖 profile，无需重新编译。建议先从真实新版本 DLL 反汇编提取完整函数/分支特征，再填入规则包；不要在未验证的情况下放宽 `offset` 或通配符范围。

## 复现与检查

```powershell
# 1. 运行内置规则单元/集成测试
dotnet test .\EdgeExtensionPatcher.Tests\EdgeExtensionPatcher.Tests.csproj -c Release

# 2. 用真实 DLL 的临时副本验证修补/还原（不会修改安装目录）
$env:EDGE_PATCHER_REAL_DLL = 'C:\Program Files (x86)\Microsoft\Edge\Application\151.0.4129.93\msedge.dll'
dotnet test .\EdgeExtensionPatcher.Tests\EdgeExtensionPatcher.Tests.csproj -c Release --filter RealDll
```

`tools/analyze.py` 保留了用于推导地址的只读分析工具（PE 解析、RIP-relative 引用扫描、Capstone 反汇编），属于维护工具，不参与补丁器运行时。
