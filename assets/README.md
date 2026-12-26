# 素材库

图片、音频和其他设计文件统一放在这里。运行素材使用与代码相同的模块名，便于独立替换和清理。

| 路径 | 内容 | 随包分发 |
| --- | --- | --- |
| `source/<模块名>/` | 分层原稿、音频工程、未压缩母版 | 否 |
| `reference/<模块名>/` | 仅供参考的草图、截图、对照图 | 否 |
| `runtime/images/<模块名>/` | 导出图片、图标、纹理 | 是 |
| `runtime/ChatBubbles/` | 输入词表、笔迹数据、语音模型与各自授权，见 [Credits](runtime/ChatBubbles/Credits.txt) | 是 |
| `runtime/audio/<模块名>/` | 界面音效、音频 | 是 |
| `runtime/fonts/<模块名>/` | 可分发字体 | 是 |
| `runtime/other/<模块名>/` | 其他必要的运行资源 | 是 |

只将本次确需分发且有使用权的文件放入 runtime。模块说明中记录来源、授权、尺寸或音频规格及用途。大文件和私人参考图在提交前单独核对。

当前工程将 runtime 文件嵌入 DLL，忽略 Markdown、目录占位和系统缩略图文件。举例来说，`runtime/images/Example/frame.png` 对应的资源名是 `assets/images/Example/frame.png`。用程序集的 `GetManifestResourceStream` 读取，路径区分大小写。需要 Godot 导入资源时同步调整构建、清单和发布验证。
