# 清溪渡口资源记录

- Game/Waterfront.cs 在运行时生成正交相机、建筑瓦面、木构、灯笼、行船、树木、人物和服饰，使用 Godot 基础网格与实例化渲染。没有引入第三方游戏美术文件。
- Game/Soundscape.cs 使用种子噪声、包络与正弦波生成 22.05 kHz 单声道水声、脚步、更鼓和集市环境声。未采样外部录音。
- docs/Waterfront.png 为本项目 Apple M5 图形窗口的实际截屏，未后期合成。
- 界面使用引擎默认字体和系统回退。正式发布前仍须核对各平台中文字体覆盖、引擎及依赖许可、最终音频和美术素材授权。

## 0.3.0

- Game/CitizenRig.cs 创建 15 个关节，以 Skeleton3D 计算姿态，MultiMesh 分批绘制服装和身体各段。Game/River.gdshader 驱动水面。角色仍使用分段刚性网格，尚待柔性衣料、更多动作和遮挡验收。
- Game/Soundscape.cs 合成 8 段 16 位 PCM，包括水、风、市集、作坊、报时、铜钱及两种脚步。逐段检查能量与峰值，尚未测混音叠加峰值。
- 本机测试使用 [Qwen 官方 GGUF](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF) 的 q4_k_m 量化模型和 llama.cpp。权重、推理服务及测试凭据均位于 .tools，未列入游戏资源。

## 0.4.1

- Game/Inkwash.gdshader 在原有正交三维场景上做像素采样、边缘着色与色阶处理。加入程序生成的街石、柳条、荷叶、锤具。仅参考经典斜俯视角色扮演游戏的构图，没有导入其他游戏的地图、角色或贴图。
- Game/CitizenRig.cs 增加坐姿与挥锤。Game/Soundscape.cs 增加原创合成的清晨鸟鸣与夜间虫鸣，共 10 段。docs/Market.png 与 docs/Waterfront.png 来自 M5 开发窗口。
