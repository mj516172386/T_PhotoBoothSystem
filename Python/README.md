# 时光印记打卡留影

本项目是根据 `E:\AI_Projects\Demo\UI` 中的效果图和拆分素材搭建的本地触屏留影应用框架。界面使用浏览器渲染，Python 在本机提供素材服务、人像抠图、照片合成和二维码分享。

## 功能

- 待机视频首页与“去留影”入口
- 四张背景图循环切换
- 触控手写留言、重写与保存
- 摄像头预览、拍照和重新拍照的 5 秒倒计时
- 本地 GPU 人像抠图，不调用第三方 API
- 背景、透明人物、留言卡片合成
- 二维码生成与局域网访问
- 页面淡入淡出与按钮按压缩放效果

## 安装

推荐安装 Python 3.12。当前机器的系统 Python 3.14 可以预览界面，但深度学习抠图库通常还没有完整支持 Python 3.14。

```powershell
cd E:\AI_Projects\Demo\photo_kiosk
.\install-gpu.bat
.\start.bat
```

浏览器打开 `http://127.0.0.1:8765`。浏览器会请求摄像头权限，请点击允许。

如果希望直接运行 PowerShell 脚本，但系统提示“禁止运行脚本”，可以仅对当前窗口临时放行：

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
.\start.ps1
```

关闭当前 PowerShell 窗口后，该临时设置自动失效。通常直接使用 `start.bat` 更方便。

## GPU 抠图

默认模型为 `birefnet-portrait`，面向人像边缘和头发丝细节。首次处理照片时会自动下载模型，之后完全在本机运行。可通过环境变量切换模型：

```powershell
$env:MATTING_MODEL = "birefnet-portrait"
$env:MATTING_MAX_SIDE = "2560"
.\start.ps1
```

模型输出会经过二次透明度修整，并在合成时添加轻微阴影，使人物更自然地融入背景。

## 公网分享

未配置时，二维码默认使用本机局域网地址，适合同一 Wi-Fi 下扫码访问。要让二维码在公网访问，需要将服务部署到有公网域名的机器，或使用内网穿透工具，并设置：

```powershell
$env:PUBLIC_BASE_URL = "https://your-public-domain.example"
.\start.ps1
```

生成的最终照片保存在 `output\share`，原始拍摄和透明人物图分别保存在 `output\captures` 与 `output\foregrounds`。

## Windows EXE

构建 Windows 应用：

```powershell
cd E:\AI_Projects\Demo\photo_kiosk
.\build-exe.bat
```

构建完成后，会在 `releases` 下生成一个带时间戳的新版本目录，并将最新交付目录写入 `releases\LATEST.txt`。进入该目录，双击以下文件启动：

```text
时光印记\时光印记.exe
```

EXE 启动后会直接打开全屏无边框桌面窗口，不会调用外部浏览器。按 `Esc` 可退出。交付时请保留整个 `时光印记` 文件夹，不要只复制单个 EXE。生成的照片会保存到 EXE 同级的 `output` 文件夹。构建过程不会覆盖正在运行的旧版本，因此可以安全地重复构建。

模型会缓存在 EXE 同级的 `models` 文件夹。当前构建脚本会自动复制已下载的模型，因此可以将整个 `dist\时光印记` 文件夹复制到展厅电脑离线使用。
