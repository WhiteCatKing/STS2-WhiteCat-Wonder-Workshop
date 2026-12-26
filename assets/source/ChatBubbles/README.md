# 联机输入资源

[来源、文件对应关系及授权](../../runtime/ChatBubbles/Credits.txt) 随数据一同内嵌。原始词典直接按 UTF-8 读取。模型文件 tiny.bin 对应 [GGML tiny 多语言权重](https://huggingface.co/ggerganov/whisper.cpp/blob/main/ggml-tiny.bin)，SHA-256 为 `be07e048e1e599ad46341c8d2a135645097a538221678b7acdd1b1919c6e1b21`，没有附带第三方推理程序。

笔迹数据来自 [Make Me a Hanzi](https://github.com/skishore/makemeahanzi) 的 graphics.txt。维护者可以在仓库根目录使用以下命令将原始数据转换为逐笔中心线。转换脚本仅用于维护素材，游戏和安装包均不需要 Python。

```
python assets/source/ChatBubbles/medians.py graphics.txt assets/runtime/ChatBubbles/medians.tsv
```
