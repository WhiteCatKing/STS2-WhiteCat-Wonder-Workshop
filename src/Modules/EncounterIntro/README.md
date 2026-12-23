# 进场白字 EncounterIntro

v0.18.1 在本机以带冲击声的白字替换“战斗开始”。模块订阅 CombatBegan、CombatEnded、房间 ChildEnteredTree、自己的 TreeExiting 和显示期的 ProcessFrame，不安装 Harmony 补丁。独立开关为 `EncounterIntro`。同名层冲突会停用本模块，不动对方节点。

## 触发和时间

- 每个 NCombatRoom 在 CombatBegan 时立即开始计时。只接收 Boss、Elite 和初始敌人中确有 BOWLBUG_ROCK 的房间。石虫优先，其他盛碗虫、普通房和战斗中增援不单独触发。按房间对象去重，换房、结束和提前退出释放自有图层与声音。
- 原版战斗横幅同时负责稍后的“玩家回合”。本模块准备完资源后，仅在符合条件的房间将 NCombatStartBanner 下 Label 的 VisibilityLayer 置零，保留背景、原版开场音和首回合提示。开战约 0.3 秒后出现白字。原版文字淡出或首回合提示接入时恢复仍由本模块持有的遮罩，若标签被移走或遮罩被改写就让出。原版行动队列不变。白字与声音同帧启动，0.18 秒内从 107.5% 收回，缓慢放大，最后 0.48 秒淡出，共约 2.1 秒。音量服从主音量和音效设置。
- CanvasLayer 127 下只有 Node2D 与 AudioStreamPlayer。绘制以 1920×1080 为基准，按可视区域等比缩放并居中。没有 Control、碰撞体、焦点、输入回调或暂停操作。第三方更高图层仍可覆盖本层。

## 文案和其他模组

默认使用当前语言的遭遇名。没有遭遇名时拼接去重后的在场怪物名，最后回退到遭遇标识。按原版房型接入新遭遇，不依赖 BossHealthBar，也不要求新增模组在名单内。若第三方把 Boss 声明为普通房或走独立战斗界面，则不会触发。切换语言时重建文字，不重播声音。

简中对照表在 [titles.tsv](../../../assets/source/EncounterIntro/titles.tsv)。骑士团伙、同族、帝皇蟹和女王使用游戏提供的怪物名称。旧日雕像简中按指定文案，其他语言读取原版台词并去掉富文本标签。其余自定义句子覆盖当前 17 套语言表。v0.115.0 缺少部分泰语名称，游戏回退到英文时使用 Thai.cs 中的补译。第三方名称以其提供的本地化为准。

## 素材与复现

- [RXLX-CHINA/EndfieldTextGenerator](https://github.com/RXLX-CHINA/EndfieldTextGenerator/tree/171603fd0dc7ca279ca153bb91ce3316963f20ee) 仅离线生成图片。使用 Python 3 和 Pillow 执行 `python assets/source/EncounterIntro/render.py <生成器仓库目录>`。生成器及其依赖代码不进入 DLL。保留五笔 98 萨卡兹副标题与底影，全角问叹号和小写拉丁字母使用 Noto Sans，保留“嗨 man？”的小写形式。只补齐缺失图片可追加 `--missing`。25 张 PNG 按文字内容匹配，变更译名时自动改用实时排版。
- 动态文字使用游戏已安装字体、生成器导出的底影与两行萨卡兹字形装饰。动态装饰按拉丁字母和字符编号排布，非原生五笔转写。字形来自罗醭坦的 [EndfieldByButan](https://github.com/lhclbt/Endfield_Font)，原字体随包嵌入，遵循 [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/)，仅限非商业使用。
- [impact.py](../../../assets/source/EncounterIntro/impact.py) 合成原创 1.78 秒、48 kHz、16 位立体声冲击音。未提取《终末地》音频。动画由 Motion.cs 编排。
- 仓库根目录执行 `dotnet run --project tests/EncounterIntro -c Release`。可另加 `-- <语言表目录>` 对本地各语言的 encounters.json 和 monsters.json 做完整校验。不要提交游戏语言表。实测步骤见 [测试清单](../../../tests/README.md)。
