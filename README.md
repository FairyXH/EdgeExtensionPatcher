# EdgeExtensionPatcher

针对 Microsoft Edge `msedge.dll` 的轻量本地补丁器。它用特征码定位而不是固定偏移，修补后会：

- 强制保持开发人员模式开启，扩展页无法真正关闭；
- 移除启动时“禁用开发人员模式扩展”的警告弹窗；
- 放宽 `InstallVerifier` 的商店/发布者信任限制，允许安装非商店的自签名或第三方签名 CRX；
- 放宽扩展安装路径的 CRX3 密码学签名判定，接受签名损坏、伪造或空签名（仍能解析公钥）的包；
- 修补/还原前自动结束全部 `msedge.exe` 进程（含后台/托盘），解除 DLL 占用后再写回。

> [!WARNING]
> 本项目会修改已签名的 `msedge.dll`，降低扩展安装的安全边界，并可能影响 Widevine/DRM 或触发安全软件提示。请只从可信来源获取扩展，并保留自动生成的备份。Edge 更新后补丁会失效。

## 当前支持

| 项 | 值 |
| --- | --- |
| 目标 | Microsoft Edge `151.x` x64 |
| 已实测构建 | `151.0.4129.93` |
| 原始 SHA-256 | `2de1091cc0ba4ccd44ca34676568b217ab2019f3f91d5c744f8d86cd1fe85bb7` |
| 修补后 SHA-256 | `2d6aac20004cfad619c78b3084b9b09d0b8837386a36f175ff50f3bd7bfbdfdc` |

`151.x` 内的点版本会尝试用特征码自动迁移；只有全部必需规则在 `.text` 中唯一命中且原字节/补丁字节校验通过时才会写入。未实测构建会在界面和日志中标注；其他大版本在未提供规则包时直接拒绝。

## 使用

1. 如有未保存的网页内容，先保存；修补/还原前程序会自动结束全部 `msedge.exe` 进程（含后台/托盘），未保存内容可能丢失。
2. 右键以管理员身份运行 `dist\EdgeExtensionPatcher.exe`（程序清单已要求管理员权限）。
3. 点击「自动检测当前 Edge」或「选择 msedge.dll...」。
4. 确认状态为“原版（已实测，可修补）”后点击「修补并备份」；程序会先结束全部 `msedge.exe`、释放 DLL 占用，再备份并替换。
5. 重启 Edge。原版备份位于同目录 `msedge.dll.edgepatcher.bak`。
6. 需要恢复时，打开工具并点击「还原原版」；还原同样会自动结束全部 `msedge.exe`。

修补过程是事务式的：先校验规则和修改后的字节/哈希，再创建并校验备份，最后写同目录临时文件并原子替换。任何一步失败都不会留下半成品；替换后还会回读校验，失败时尝试用备份恢复。

## 风险与限制

- 修改 `msedge.dll` 会使 Microsoft 的 Authenticode 签名失效；部分受保护内容（如 Widevine/Netflix）可能失效。
- 放宽扩展信任和 CRX 签名校验是本工具的需求，但会扩大恶意扩展的攻击面。
- `crx_file::Verify` 为共享校验实现，放宽会同时影响该 DLL 内其它 CRX 校验调用；不涉及系统证书库或 HTTPS 校验。
- 完全不包含公钥的 CRX 无法推导扩展 ID，仍可能被拒绝；能解析公钥但签名无效的包会被接受。
- 修补和还原前会自动结束全部 `msedge.exe` 进程（含后台/托盘），未保存的页面内容可能丢失；不修改注册表策略、不修改用户 Preferences、不联网下载规则。
- 仅支持 x64 PE 的 `msedge.dll`，不支持 ARM64 或 x86。

## 多版本规则包

内置规则在 `EdgeExtensionPatcher.Core\Rules\edge-rules.json`，编译进 Core 后嵌入 EXE。可在 EXE 同目录放一个 `rules.local.json`，schema 相同，按 `profile.Id` 追加或覆盖 profile，无需重新编译。

规则要点：

- 特征码支持 `??` 通配符；待修改字节在特征码中也应为通配符，以保证原版和已修补态都能定位。
- 每条规则的所有 edit 必须同时处于“全原版”或“全修补”状态。
- 同一规则命中多个不同地址会整体拒绝。
- 建议新版本先用 `tools/analyze.py` 和真实 DLL 反汇编确认完整函数/分支，再写规则；详细说明见 [`docs/PATCH_ANALYSIS.md`](docs/PATCH_ANALYSIS.md)。

## 构建

要求：.NET 8 SDK/桌面运行时（本项目已在 SDK 10/11 + .NET 8 运行时环境构建）。

```powershell
# 测试 + 发布单文件
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 仅发布
powershell -ExecutionPolicy Bypass -File .\build.ps1 -SkipTests
```

产物：`dist\EdgeExtensionPatcher.exe`（框架依赖单文件，本机约 230 KB，需要 .NET 8 Desktop Runtime）。

真实 DLL 副本测试：

```powershell
$env:EDGE_PATCHER_REAL_DLL = 'C:\Program Files (x86)\Microsoft\Edge\Application\151.0.4129.93\msedge.dll'
dotnet test .\EdgeExtensionPatcher.Tests\EdgeExtensionPatcher.Tests.csproj -c Release --filter RealDll
```

## 项目结构

```text
EdgeExtensionPatcher/
├─ EdgeExtensionPatcher/          # WinForms UI、UAC 清单
├─ EdgeExtensionPatcher.Core/     # PE 解析、特征扫描、规则、备份/原子替换
│  └─ Rules/edge-rules.json       # 内置多版本规则
├─ EdgeExtensionPatcher.Tests/    # xUnit 单元测试与真实 DLL 副本集成测试
├─ tests/fixtures/unpacked-test/  # 临时实测用未打包扩展
├─ tools/analyze.py               # 维护用只读反汇编/引用扫描工具
├─ docs/PATCH_ANALYSIS.md         # RVA、字节、补丁依据
├─ docs/VERIFICATION.md           # 验证记录与未自动化项
├─ docs/AGENT_CONTEXT.md          # 跨会话上下文
├─ build.ps1
└─ THIRD_PARTY_NOTICES.md
```

## 复用与致谢

本项目复用了以下开源项目的特征思路/规则数据，详见 [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md)：

- `Ceiridge/Chrome-Developer-Mode-Extension-Warning-Patcher`（GPL-3.0）：Edge 告警函数特征与多版本特征规则模型。
- `Huytdn123/chrome-mv2-patch` / `Sketchystan1/chrome-mv2-patch`（MIT）：`InstallVerifier` 的 `from_webstore` 分支补丁思路、`.text` 唯一特征、失败即拒绝及备份/还原设计。

## 许可证

GPL-3.0，见 [`LICENSE`](LICENSE)。
