# 第三方开源许可（Android 版）

涟音 BiliDown Android 版使用了以下第三方开源组件。本项目整体以 **GNU General Public License v3.0（GPL-3.0）** 发布（完整条款见项目根目录 `LICENSE`）；以下第三方组件仍遵循各自的许可协议，各组件的版权归其各自作者所有。以下信息仅供参考，具体条款以各项目官方发布为准。

## 1. AndroidX 与 Jetpack

- **组件**：androidx.core:core-ktx、androidx.appcompat:appcompat、androidx.activity:activity-ktx、androidx.recyclerview:recyclerview、androidx.constraintlayout:constraintlayout、androidx.lifecycle:lifecycle-runtime-ktx、androidx.documentfile:documentfile、androidx.multidex:multidex
- **用途**：Android 基础组件、界面兼容、生命周期与协程、文档目录访问、多 Dex 支持。
- **许可**：Apache License 2.0
- **项目地址**：https://android.googlesource.com/platform/frameworks/support
- **版权**：Copyright The Android Open Source Project

## 2. Material Components for Android

- **组件**：com.google.android.material:material:1.11.0
- **用途**：Material 3 按钮、卡片、图标按钮、输入控件等基础组件（在其上应用微涟 M3 令牌与圆角）。
- **许可**：Apache License 2.0
- **项目地址**：https://github.com/material-components/material-components-android
- **版权**：Copyright Google LLC

## 3. Kotlin 与 Kotlin 协程

- **组件**：org.jetbrains.kotlin:kotlin-stdlib、org.jetbrains.kotlinx:kotlinx-coroutines-android:1.7.3
- **用途**：应用主要开发语言与异步任务调度。
- **许可**：Apache License 2.0
- **项目地址**：https://github.com/JetBrains/kotlin 、https://github.com/Kotlin/kotlinx.coroutines
- **版权**：Copyright JetBrains s.r.o. and Kotlin Programming Language contributors

## 4. FFmpegKit

- **组件**：com.arthenica:ffmpeg-kit-full:6.0-2
- **用途**：在 Android 设备上执行 FFmpeg 无损封装（`-c copy`）与音频提取。
- **许可**：LGPL / GPL（ffmpeg-kit 项目整体以 LGPL 3.0 为主，其内置的 FFmpeg 与部分外部库可能包含 GPL 组件，具体以 AAR 内附带的 LICENSE / 上游发布说明为准）
- **项目地址**：https://github.com/arthenica/ffmpeg-kit
- **版权**：Copyright Arthenica and FFmpeg contributors

## 5. FFmpeg

- **组件**：FFmpeg（通过 FFmpegKit 打包的 `libavcodec`、`libavformat`、`libavutil`、`libavfilter`、`libswscale`、`libswresample` 等）
- **用途**：媒体容器封装与流复制。
- **许可**：LGPL 2.1+ / GPL 2.0+（取决于编译时启用的组件）
- **项目地址**：https://ffmpeg.org
- **版权**：Copyright FFmpeg developers

## 6. 哔哩哔哩相关接口与播放器

- **用途**：本软件通过公开的 B 站 Web 接口获取视频信息、播放地址、稍后再看与收藏夹数据，并在 WebView 中加载 B 站官方登录页与官方播放器进行预览。
- **声明**：Bilibili、哔哩哔哩名称与相关商标归上海幻电信息科技有限公司等权利人所有。本软件与哔哩哔哩官方无隶属、代理或合作关系，不包含 B 站任何专有代码或未授权素材。

## 7. 字体与图标

- **图标**：本软件界面使用 Material Symbols 风格路径绘制的矢量图标（Apache License 2.0，Google LLC），以及开发者 ManYi（LuLu）原创绘制的应用启动图标。
- **字体**：使用 Android 系统默认无衬线字体（sans-serif），不随应用分发额外字体文件。

## 8. 开发工具（不随应用分发）

- Gradle 8.7（Apache License 2.0）
- Android Gradle Plugin 8.5.2（Apache License 2.0）
- Android SDK Build-Tools 34.0.0、Android SDK Platform 34（Android SDK License）

---

如你对本许可清单有任何疑问，或认为本软件侵犯了你的合法权益，请通过 womanyi2023@outlook.com 联系开发者，我们将及时核实并处理。

**© 2026 ManYi（LuLu） · 涟音 BiliDown Android v1.2.1**
