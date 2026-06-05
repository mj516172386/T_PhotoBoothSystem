# T_PhotoBoothSystem - 时光印记 AI人脸抠图留影亭

## 目录结构

```
T_PhotoBoothSystem/
├── Unity/                        # Unity 2022.3.62 URP 工程
│   ├── Assets/
│   │   ├── Scripts/PhotoBoothApp.cs   # 核心 MonoBehaviour（单文件）
│   │   ├── Resources/PhotoBooth/      # UI资源（图片、字体、视频）
│   │   ├── Res/                        # URP渲染管线配置
│   │   ├── Settings/                   # URP Global Settings
│   │   ├── Editor/                     # 场景创建工具
│   │   └── StreamingAssets/PhotoKiosk/ # 抠图服务入口
│   ├── Packages/                   # Unity包依赖（精简版）
│   └── ProjectSettings/            # Unity工程配置
│
└── Python/                        # AI抠图服务
    ├── matting.py                  # 抠图核心（rembg + birefnet-portrait）
    ├── server.py                   # HTTP服务（Bottle）
    ├── desktop_app.py              # 桌面应用入口
    ├── requirements.txt            # Python依赖
    ├── photo-kiosk.spec            # PyInstaller打包配置
    ├── install-gpu.bat/ps1         # GPU依赖安装脚本
    ├── build-exe.bat/ps1           # 打包脚本
    ├── start.bat/ps1               # 启动脚本
    └── static/                     # Web管理界面
```

## 技术栈

| 层 | 技术 |
|---|------|
| 前端 | Unity 2022.3 + URP 14 + C# MonoBehaviour |
| 后端 | Python 3.12 + Bottle HTTP Server |
| 抠图 | rembg + birefnet-portrait (ONNX) |
| 推理 | ONNX Runtime GPU (CUDA 12 + cuDNN 9) |
| 合成 | Pillow + qrcode |
| 打包 | PyInstaller |

## 快速开始

### 1. 安装Python抠图服务

```bash
cd Python
install-gpu.bat       # 安装CUDA版依赖（推荐）
# 或 install-gpu.ps1
```

首次运行会自动下载 birefnet-portrait 模型（约928MB）。

### 2. 启动抠图服务

```bash
cd Python
start.bat             # 启动HTTP服务 (127.0.0.1:8765)
```

### 3. 打开Unity工程

用 Unity 2022.3.62 打开 `Unity/` 目录，按 Play 运行。
PhotoBoothApp 会自动检测并连接抠图服务。

### 4. 打包分发

```bash
# 1. 打包Python服务为独立exe
cd Python
build-exe.bat

# 2. 将 dist/时光印记/ 复制到 Unity StreamingAssets
# 3. Unity Build Windows Player
```

## 抠图模型

本项目使用 **birefnet-portrait**（928MB ONNX格式），由rembg首次运行时自动下载。
模型存放路径由环境变量 `U2NET_HOME` 控制，默认为 `models/` 目录。

模型下载看这里：
通过网盘分享的文件：birefnet-portrait模型.zip
链接: https://pan.baidu.com/s/1pORDi7oM2Ib79MEKg3bb5Q 提取码: 6666 
--来自百度网盘超级会员v7的分享