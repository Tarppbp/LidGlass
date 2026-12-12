# 合盖助手 · LidGlass

Windows 11 笔记本合盖运行工具。一个开关控制插电和电池两种状态，关闭后还原之前的电源设置。

[下载 Windows x64 单文件程序](发布/合盖助手.exe) · [使用说明和测试记录](使用说明.md)

<img src="预览/浅色.png" width="420" alt="浅色模式"> <img src="预览/深色开启.png" width="420" alt="深色模式">

点击或拖动开关即可启用。关闭窗口会收起到托盘，右键托盘图标可切换或退出。默认在电池供电且开关开启时，电量降至 15% 会请求休眠。请保持通风，放进包前先确认电脑已睡眠或关机。

## 构建

在 Windows x64 上用 PowerShell 运行以下命令。需要系统自带的 .NET Framework 4.8。

```powershell
.\build.ps1 -Tests -Preview
.\build.ps1 -Release -Art
```
