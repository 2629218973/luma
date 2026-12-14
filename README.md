<p align="center"><img src="www/assets/logo.png" width="88" alt="映屿"></p>

# 映屿 Luma

个人使用的 Windows x64 本地电影与剧集管理器。联网时补全资料，离线时仍可搜索、浏览和播放已入库的本地视频。

## 使用

1. 启动 `Luma.exe`，点击右上角的文件夹加号，添加影片目录。
2. 如需联网补全，在设置里填写自己的 TMDB 密钥并开启在线补全。识别结果、图片和进度会保存在本机。
3. 在首页自定义栏目和排列顺序，或从「继续观看」接着播放。原始视频需保留在可访问的位置。

详细的命名示例、快捷键和恢复步骤见[映屿使用说明](映屿使用说明.txt)。

## 从源码构建

在 Windows x64 上使用 .NET 8 SDK 和 Edge WebView2 Runtime。将 `ffmpeg.exe` 和 `ffprobe.exe` 所在目录添加到 PATH。在仓库根目录用 PowerShell 执行以下命令。首次还原 NuGet 依赖需要联网。

```powershell
dotnet build .\Luma.csproj -c Release
dotnet run --project .\Tests\Recognition.csproj -c Release
.\Publish.ps1 -Destination .\artifacts\Luma
.\artifacts\Luma\Luma.exe
```

发布脚本会将运行时、播放器、网页资源及视频分析工具放进输出目录。移动程序时请保留整个目录。

## 数据与备份

仓库存放源码、构建脚本、测试和内置样片。个人片库保存在 `%LOCALAPPDATA%\LumaCinema`。备份观看进度、资料和海报时，先退出程序，再单独复制该目录。原始影片也需另行备份。

## 第三方资源

- 《Sintel》预告片及截帧 © Blender Foundation，采用 CC BY 3.0。部分图片经过裁剪、镜像或调色。来源及署名见[使用说明](映屿使用说明.txt)。
- [Lucide 图标许可](www/assets/Lucide-LICENSE.txt)
- This product uses the TMDB API but is not endorsed or certified by TMDB.
