# 副屏面板

玩《深空当铺》时，可以把背包或机器窗口拖到副屏，主屏留给柜台。整理货物时，直接把物品拖到另一块屏幕的容器里就行，框选的物品也能一起拖。下次读档，窗口还在上次摆好的位置。

## 安装

把 Windows 的多显示器模式设为「扩展」，让游戏按原生分辨率铺满主屏。从 [GitHub Releases](https://github.com/CH4ACKO3/ProbablyStolenMods/releases?q=SecondScreenPanels) 下载压缩包，将里面的 `SecondScreenPrototype` 文件夹解压到游戏的 `Mods` 目录，启用「副屏面板」后重启游戏。

暂停游戏打开设置，可以更改副屏开关的主键和组合键。与[窗口视图](../WindowViews)一起使用时，可以在两个屏幕切换布局。

## 操作

副屏默认开启。按住窗口拖过两块屏幕相接的边缘就能换屏。过夜时窗口会留在原处，外出时收起，回店后恢复。

| 快捷键 | 操作 |
| --- | --- |
| Ctrl+F9 | 把鼠标下的窗口移到另一屏 |
| Ctrl+Shift+F9 | 开关副屏 |
| Ctrl+Shift+F10 | 取消拖动，收回窗口并关闭副屏 |

其他模组可以引用 `SecondScreen.dll`，用 `SecondScreenApi.Register` 把自定义窗口放到副屏，或让窗口跟随正在查看的物品。[窗口 API](source/SecondScreenApi.cs)
