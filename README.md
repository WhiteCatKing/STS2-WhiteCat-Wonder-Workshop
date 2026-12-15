# 压迫感战斗UI/Oppressive Combat UI

《杀戮尖塔 2》的本地界面 Mod。各块 UI 独立开发，联机时允许队友不安装。

**当前进度**　只有工程骨架，还没有可用 UI、初始版本或发布包。首次能在游戏内正常使用时开始记版本。此后以 [更新日志](CHANGELOG.md) 为准。

## 常用入口

| 要做什么 | 去哪里 |
| --- | --- |
| 开始修改 | [项目规则](AGENTS.md) |
| 添加一个 UI | [模块目录和开发约定](src/Modules/README.md) |
| 找图片、音频或源文件 | [素材库](assets/README.md) |
| 查看构建、部署和日志命令 | [开发与发布](docs/开发与发布.md) |
| 检查实际效果和联机兼容性 | [测试清单](tests/README.md) |

日常开发使用 .NET 9、C# 和本机游戏程序集。内部标识固定为 `OppressiveCombatUI`。Windows 路径使用全角斜杠 `／`，游戏显示名使用半角 `/`。

## 到哪里拿成品

首次实现 UI 并运行部署脚本后，直接打开桌面快捷方式。在仓库最外层找到 **OppressiveCombatUI** 文件夹，整夹可放入游戏的 `mods`。脚本会自动完成本机复制。同层的 **OppressiveCombatUI.zip** 供上传或分享，解压到 `mods` 即可。不要同时安装两份。

只检查工程能否编译时，在仓库中运行以下命令，不会改动游戏。

```powershell
dotnet build .\src\OppressiveCombatUI.csproj -c Release
```
