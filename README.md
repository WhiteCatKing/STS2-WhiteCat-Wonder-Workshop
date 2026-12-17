# 压迫感战斗UI/Oppressive Combat UI

《杀戮尖塔 2》的本地界面 Mod。各模块独立开发，只改变本机画面和声音。联机兼容性尚待实测。

**v0.9.0**　[遗物背包](src/Modules/RelicGrid/README.md) 默认在左侧偏下，点击「背包」收起或展开，按住拖动可移动整组。拖一件遗物时，只有失去背包连接的分支会跟着移动。松开后整块吸附，横、竖、对角均可连接。短按遗物仍可查看详情。布局跟随本次运行界面，不写入存档。

[Boss 和精英顶部血条](src/Modules/BossHealthBar/README.md) 使用用户提供的《死亡细胞》普通红条切片，将原血条上的毒、灾厄和其他前景色段映射到像素条的明暗纹理中。每段扣血都会独立变白、下落和淡出。每段左端显示对应怪物的格挡盾和数字，中央显示白字黑边的血量，状态图标在对应段下方逐行居中。预选时，新版顶部血条会亮起圆角流动金框。同排按出场位置和生命上限分段，爪牙另起一排。阵亡段变灰，复活后原位恢复。普通房保留原版血条。[怪物受击音效](src/Modules/MonsterHitSound/README.md) 随敌方每个正伤害数字播放。详见 [更新日志](CHANGELOG.md)。

## 与其他 Mod 共存

检测到其他 Mod 接管同一布局或重复提供跳字音效时，仅停用相应模块，并在游戏日志中记录原因。自动停用持续到重启。其他作者独立绘制的界面和通过独立音频系统播放的效果可能无法自动识别。

如需手动让出功能，在游戏的 `mods/OppressiveCombatUI/disabled-modules.txt` 中每行填写一个模块标识，保存后重启。填 `BossHealthBar` 让出整套怪物顶部血条，填 `MonsterHitSound` 停用附加受击声，填 `RelicGrid` 恢复原版遗物栏。删除相应行后重启恢复。不创建此文件时默认启用全部模块。

## 常用入口

| 要做什么 | 去哪里 |
| --- | --- |
| 跳到指定 Boss 或精英房 | [24 条控制台指令](Boss和精英房间指令.txt) |
| 开始修改 | [项目规则](AGENTS.md) |
| 添加一个 UI | [模块目录和开发约定](src/Modules/README.md) |
| 找图片、音频或源文件 | [素材库](assets/README.md) |
| 查看构建、部署和日志命令 | [开发与发布](docs/开发与发布.md) |
| 检查实际效果和联机兼容性 | [测试清单](tests/README.md) |

日常开发使用 .NET 9、C# 和本机游戏程序集。内部标识固定为 `OppressiveCombatUI`。Windows 路径使用全角斜杠 `／`，游戏显示名使用半角 `/`。

## 到哪里拿成品

打开桌面快捷方式即可进入仓库。在仓库最外层找到 **OppressiveCombatUI** 文件夹，整夹可放入游戏的 `mods`。脚本会自动完成本机复制。同层的 **OppressiveCombatUI.zip** 供本地安装和备份，解压到 `mods` 即可。不要同时安装两份。

只检查工程能否编译时，在仓库中运行以下命令，不会改动游戏。

```powershell
dotnet build .\src\OppressiveCombatUI.csproj -c Release
```
