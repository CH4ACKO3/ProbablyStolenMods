# 深空当铺模组 · Probably Stolen Mods

| 模组 | 玩法 | 安装 |
| --- | --- | --- |
| [鼠标快捷操作](mods/MouseShortcuts) | 用鼠标快速交易、搬运物品和倒水 | [Steam 工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3831369892) |
| [副屏面板](mods/SecondScreenPanels) | 把面板和物品拖到第二块屏幕 | [Steam 工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3851558606) |
| [窗口视图](mods/WindowViews) | 按住左 Alt 切换桌面布局，跨视图拖放 | [GitHub Releases](https://github.com/CH4ACKO3/ProbablyStolenMods/releases?q=WindowViews) |

三个模组可分别安装。窗口视图支持单屏，搭配副屏面板时会记住两个屏幕的布局。

## 构建与发布

本机用 PowerShell 7 运行 `./Tools/Build.ps1 -Mod WindowViews -GameDir '游戏目录'`。安装包输出到 `artifacts/WindowViews/package`。

Actions 的 **Mod builds and releases** 可以选择项目进行构建或检查 Steam 登录。正式发布时，先更新对应项目的 manifest、csproj 和版本说明，然后推送形如 `WindowViews/v0.1.0` 的标签。前缀使用目录名 `MouseShortcuts`、`SecondScreenPanels` 或 `WindowViews`。工作流只为该模组创建 Release、上传工坊并回下载校验。两个旧模组沿用原工坊条目，新模组在首个发布标签上创建并绑定自己的条目。

三个项目共用加密构建引用和 `steam-workshop` 发布环境。Steam 上传按顺序执行。
