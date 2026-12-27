# 涟音 BiliDown

一款支持 **4K / Hi-Res / 番剧 / 电影** 的 Windows 哔哩哔哩下载器，C# / .NET 8 Windows Forms，自绘浅色界面。

- **作者**：ManYi（LuLu）
- **邮箱**：womanyi2023@outlook.com
- **版本**：v1.3.0（2026-12-23，已下载文件管理版）
- **支持系统**：Windows 10 1809 ～ Windows 11 26H2（x64）

![下载页](docs/screenshots/main-download.png)

## 快速开始

- 安装版：运行 `dist\LianyinBiliDown-1.3.0-Setup-x64.exe`，按向导安装。默认按当前用户安装到 `%LOCALAPPDATA%\Programs\LianyinBiliDown`，无需管理员权限。
- 绿色版：解压 `dist\LianyinBiliDown-1.3.0-win-x64.7z`，运行目录中的 `LianyinBiliDown.exe`。设置、登录凭据、缓存与默认下载均在程序旁的 `data\` 与 `Downloads\`。
- v1.2.0 新增：收藏夹翻页与加载更多、搜索 B 站视频 / 番剧、读取本地 B 站缓存并无损合成、下载页直接管理 / 删除已下载文件、输入框一键清空、下载预计时间与 FFmpeg 合成真实进度。
- v1.3.0 调整：首页底部的已下载文件管理改为默认折叠的折叠条（点击可展开 / 收起），完整的已下载文件管理移动到侧边栏新增的「已下载」页面（打开 / 删除 / 刷新 / 打开下载目录）。
- 使用说明、画质/音轨说明、构建步骤与常见问题见 [docs/README.md](docs/README.md)。
- 用户协议与免责声明：[docs/用户协议与免责声明.md](docs/用户协议与免责声明.md)
- 更新日志：[docs/更新日志.md](docs/更新日志.md)
- 第三方开源许可：[docs/第三方开源许可.md](docs/第三方开源许可.md)

## 界面预览

| 番剧 / 电影 | 任务队列 | 网页登录 |
| --- | --- | --- |
| ![](docs/screenshots/bangumi.png) | ![](docs/screenshots/queue.png) | ![](docs/screenshots/login.png) |

| 稍后再看 / 收藏夹 | 官方播放器预览 | 直链导出 |
| --- | --- | --- |
| ![](docs/screenshots/library.png) | ![](docs/screenshots/preview.png) | ![](docs/screenshots/direct-links.png) |

## 构建

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

产物在 `dist\`，包含 Inno Setup 自包含安装包、绿色 7z、SHA256SUMS.txt。依赖与共享运行库见 `docs/README.md`。

## 免责声明

本软件与哔哩哔哩（Bilibili）官方无隶属关系。下载内容版权归原作者与出品方所有，请仅用于个人学习、欣赏或合法备份，勿用于商业传播。完整条款见用户协议与免责声明。

## 开源许可

本项目以 **GNU General Public License v3.0（GPL-3.0）** 开源，完整条款见 [LICENSE](LICENSE)。你可以自由使用、研究、修改与再分发，但再分发衍生作品时须继续以 GPL-3.0 发布并保留版权与许可声明。

---
© 2026 ManYi（LuLu）· 涟音 BiliDown v1.3.0 · womanyi2023@outlook.com
