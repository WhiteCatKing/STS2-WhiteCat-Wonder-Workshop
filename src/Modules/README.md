# UI 模块目录

开始一个功能时在这里建立独立子目录，再在下表登记。按界面职责拆分，避免按文件类型把多个 UI 混在一起。

| 模块 | UI 范围 | 入口与说明 | 状态 |
| --- | --- | --- | --- |
| WorkshopSettings | 右上角工坊入口、十项本机开关及停用原因 | [说明](WorkshopSettings/README.md) · [入口](WorkshopSettings/Module.cs) | v0.28.0 |
| ChatBubbles | 联机气泡样式与预览、鼠标键盘、候选输入、手写、离线语音与本局历史 | [说明](ChatBubbles/README.md) · [入口](ChatBubbles/Module.cs) | v0.28.0 |
| PartyRanking | 头像和单个图标悬停查看状态、加粗双条和条内数字、升名抬起落位、榜首流光金冠，沿用律析指标与设置，浮窗切换和玩家栏临时移位后恢复 | [说明](PartyRanking/README.md) · [入口](PartyRanking/Module.cs) | v0.28.1 |
| EncounterIntro | Boss、精英与盛碗虫（石）的多语言白字替换开场提示，保留底影与冲击声 | [说明](EncounterIntro/README.md) · [入口](EncounterIntro/Module.cs) | v0.18.1 |
| BossHealthBar | Boss 和精英分段血条、悬停查看整组或单个状态、按血量分色、死亡淡出、原位复活与流动金框、异蛙分裂同排、临时布局冲突解除后恢复 | [说明](BossHealthBar/README.md) · [入口](BossHealthBar/Module.cs) | v0.28.1 |
| MonsterHitSound | 敌方伤害跳字音效 | [说明](MonsterHitSound/README.md) · [入口](MonsterHitSound/Module.cs) | v0.28.0 |
| RelicGrid | 本机遗物点选、框选、整组拖动、分支跟随、吸附和收放 | [说明](RelicGrid/README.md) · [入口](RelicGrid/Module.cs) | v0.26.0 |
| MapUI | 地图右手羽笔与常转齿轮、左手橡皮、跟随工具栏和快捷键 0.2 秒换手、可逆动画与出窗沿边跟随、临时光标释放后恢复 | [说明](MapUI/README.md) · [入口](MapUI/Module.cs) | v0.28.0 |
| MapRotation | 地图横竖切换、视距标尺、拖动回弹和本机偏好 | [说明](MapRotation/README.md) · [入口](MapRotation/Module.cs) | v0.13.0 |
| StarBrush | 屏幕星空、实心圆头、短拖尾，Steam 与本机双开按作者切换外观 | [说明](StarBrush/README.md) · [入口](StarBrush/Module.cs) | v0.18.4 |
| BrushSize | 联机粗笔实际涂抹、单机笔宽、右键复位、圆窗预览及星空勾选框 | [说明](BrushSize/README.md) · [入口](BrushSize/Module.cs) | v0.18.4 |

## 目录约定

```text
src/
  WhiteCatWonderWorkshop.csproj
  Bootstrap/
    EntryPoint.cs           游戏入口，隔离每个模块的启动异常
    ModuleCatalog.cs        注册模块工厂
  Core/
    IUiModule.cs            挂载和释放契约
  Modules/
    <模块名>/
      README.md             目标、挂钩位置、素材清单、回退和测试
      Module.cs             实现 IUiModule
      Views/                节点、布局和动效，按需创建
      Hooks/                只关联本模块的游戏 UI 事件或补丁
      Settings/             本机展示参数，按需创建
```

## 接入和移除

1. 用稳定英文名命名代码目录和素材子目录。模块的构造函数不接触游戏状态。在 `Attach(Action<string> disable)` 中挂载。即使只完成部分挂载，`Dispose()` 也应能安全重复调用。
2. 在 `ModuleCatalog.CreateFactories()` 中登记标识和工厂，例如 `("Example", () => new Modules.Example.Module()),`，将 Example 换成实际目录名。入口捕获启动异常。事件回调、场景退出和重连的异常处理由模块负责。
3. 记录操作了哪些原版节点和属性、如何恢复。场景退出时释放相关资源，避免缓存已销毁的 Godot 节点。不能用一个模块的加载顺序保证另一个模块正常工作。
4. 临时移除工厂注册，确认原版 UI 及其余模块可独立工作。删除模块时移除注册、模块目录和专属素材，更新索引。
5. 各模块自行检查独占节点与挂钩，遵守 [兼容规则](../../AGENTS.md)。发现冲突时停止写入并调用 `disable(原因)`，在绘制或补丁回调内应延迟到安全时点卸载。入口只按注册标识移除这个实例。注册标识同时用作 `disabled-modules.txt` 的逐行开关。
