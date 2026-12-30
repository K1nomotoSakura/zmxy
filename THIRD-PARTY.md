# 第三方软件声明

项目中原生开发的启动器、原创演示和联机同步桥之外，下列组件分别按上游许可证使用；不同许可不自动适用于其他项目文件。

- **Ruffle 桌面版 0.8.0**：<https://github.com/ruffle-rs/ruffle/releases/tag/v0.8.0>，MIT 或 Apache-2.0 双许可证。随运行组件发行的原始许可证及第三方声明见 `runtime/ruffle/LICENSE.md`。
- **Ruffle Web 0.8.0**（可选本地网页模式）：<https://www.npmjs.com/package/@ruffle-rs/ruffle>。随包保留 `LICENSE_MIT` 与 `LICENSE_APACHE`。
- **Python 3.14.11 Windows x64 嵌入版**：<https://www.python.org/>。随包保留原始 `runtime/python/LICENSE.txt`，含 PSF 许可证、第三方库许可证与 Microsoft Distributable Code 适用的额外条款。
- **本地服务源码及改编网页**：`han-yi-1212/zmxy3-offline-deploy` 中的 MIT 许可部分，作者与许可见 `runtime/local3/NOTICE.txt`、`runtime/local3/LICENSE`。

### Windows 运行时的附加条件

随附 Python Windows 发行版包含 Microsoft Distributable Code。该部分仅用于 Microsoft 操作系统、运行时或应用平台；打开或使用包含该运行时的组件前，应阅读并接受本节及原许可证中的附加条件。使用及再分发时必须保留版权、商标、专利等声明，不得使用 Microsoft 商标暗示其认可或赞助，不得用于恶意、欺骗或非法程序，并应遵守 `runtime/python/LICENSE.txt` 中的适用附加条件。再分发者须将相应条件传达给下一接收方并要求其接受。使用和再分发者若不接受这些条件，应不使用或再分发该部分，并自行合法取得适用的运行环境。

原版游戏、图像、商标、音乐、音效不属于上述软件许可，本项目的组件发布不包含这些游戏资源。
