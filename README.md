# 副屏面板

在副屏打开容器和机器面板，直接在两个屏幕之间拖动物品。手动安装时，从 [GitHub Releases](https://github.com/CH4ACKO3/SecondScreenPanels/releases) 下载版本包，将其中的 `SecondScreenPrototype` 文件夹解压到游戏的 `Mods` 目录，在模组管理中启用「副屏面板」并重启游戏。使用 Windows 扩展桌面，并让游戏以原生分辨率铺满主屏。游戏自行切换到同尺寸的无边框窗口时，副屏仍可拖放。

- 进入游戏后，副屏面板区默认开启。**Ctrl+Shift+F9** 在本次游戏中切换开关，关闭时把容器面板收回主屏。
- Esc 继续处理主屏操作。副屏窗口可以用关闭按钮收起。游戏存档时会记录副屏上打开的机器、容器和物品详情窗口；读回同一存档时会恢复位置和前后顺序。
- 在店内睡觉、结算和过夜时，副屏保留已打开的窗口。进入外出地图或访问地点时，副屏清空并停止接收输入。回店后，仍打开的容器会回到原副屏位置。
- 机器和容器首次打开时跟随物品，之后在上次关闭的屏幕和位置重开。每件物品分别记忆，随存档保存。物品详情、水容器的水质或化学扫描，以及鉴定助手面板跟随目标物品。右键菜单和整理菜单跟随操作所在屏幕。
- 按住容器原本可拖动的位置，经过 Windows 显示设置中两屏相接的边缘即可换屏。面板跟随原来的抓取点，松手后会调整到目标屏的可见范围。也可以用 **Ctrl+F9** 将指针下的面板直接移到另一屏。
- 跨屏搬运单个物品或单个堆叠时，保持按住鼠标，在目标容器的格子上松手。在同一屏内框选多个物品后，可以把整组拖到另一屏的物品或容器上。
- 拿起容器时，已经打开的内容窗口会暂时收起；放下或取消拖动后，会在原屏幕、原位置重新打开。装备的工具图标会跟随鼠标跨屏，可以在另一屏选择目标。
- **Ctrl+Shift+F10** 可取消当前物品拖动、收回所有面板并关闭副屏功能。Unity 的副屏输出窗口在退出游戏时释放。

副屏按自身原生像素绘制，窗口和物品按两屏分辨率等比换算；相同比例的屏幕可容纳同样多的格子。面板使用游戏主屏和 Unity 识别的第二块显示器。跨屏拖动跟随系统指针所在的显示器，无须配置左右或上下方向。游戏显示模式改变后，模组会收回面板，恢复支持的模式后按本次开关状态重新开启。

## 给扩展作者：窗口 API v1

编译时引用本模组的 `SecondScreen.dll`（项目引用设置 `Private=false`）。直接接入时，让玩家先加载副屏模组，再加载扩展。发布扩展时只分发自己的 DLL。也可以按下文的可选依赖方式兼容未安装副屏模组的玩家。在 Unity 主线程创建窗口后注册一次即可。窗口仍由扩展负责打开、更新内容和关闭。使用固定层 ID 和窗口 ID 的 `CustomUIWindow` 再次注册并显示时，可恢复同一存档里的副屏位置。

```csharp
using SecondScreen;

// 常驻副屏的只读订单清单
CustomUIWindow orders = CustomUIManager.Window("my_mod.orders", "订单")
    .AddLabel("等待交付：2 个水瓶")
    .SetDraggable(true)
    .Show();
SecondScreenApi.Register(orders, WindowPlacement.PreferSecondary);

// 详情面板随被查看的物品换屏。detail 可以是 PixelWindow 或 CustomUIWindow。
SecondScreenApi.Register(detail, WindowPlacement.FollowSource, item.handler.transform);
```

| 接口 | 用途 |
| --- | --- |
| `SecondScreenApi.ApiVersion` | 当前接口版本为 `1`。 |
| `SecondScreenApi.IsAvailable` | 副屏已启用，且当前场景可显示副屏内容时为 `true`。 |
| `Register(window, placement, source = null)` | 两种窗口各有一个重载。返回 `true` 表示已登记。单屏、手动关闭或离店时仍可登记，副屏可用后自动按策略放置。 |
| `GetDisplay(transform)` | 返回窗口或元素所属 Canvas 的实际显示器编号，主屏为 `0`，副屏为 `1`。空引用或没有 Canvas 时返回 `-1`。 |
| `Unregister(window)` | 结束托管并将副屏窗口交回主屏，窗口内容和打开状态由扩展继续管理。 |

- `FollowSource` 接受物品、来源面板或控件的 `Transform`。切换鉴定目标时，用同一窗口和新来源再次注册。注册时缺少来源、来源在窗口自身内部或窗口已销毁，返回 `false`。原来源销毁后，自动跟随的窗口回到主屏。
- `PreferSecondary` 适合长期查看的工具面板。玩家可以用 **Ctrl+F9** 将指针下的面板换屏，也可以拖动可拖窗口越过屏幕边缘。手动选择在这次注册期间有效；重复登记相同策略和来源会保留玩家选择。改变策略、改变来源或解除后重新注册会重设选择。
- 切换显示器时使用同一个游戏窗口，原版库存继续处理物品拖放。离店时副屏清空，回店后恢复窗口策略。窗口销毁时会自动清理登记；扩展在自己的停用回调中应对仍存活的窗口调用 `Unregister`。

### 可选依赖

如果扩展也面向未安装副屏模组的玩家，先照常创建主屏窗口，再检查已加载模组。将强类型 API 调用放在单独的方法中；该方法的参数、返回类型、扩展入口和静态字段都使用游戏或框架类型。这样 Mono 在缺少副屏 DLL 时也能加载扩展的普通窗口代码。

```csharp
static void RouteOrdersIfAvailable(CustomUIWindow orders)
{
    bool installed = ModLoader.Mods.Exists(m =>
        m.Manifest.ID == "ch4acko3_second_screen_prototype" && m.IsEnabled &&
        m.Assembly?.GetType("SecondScreen.SecondScreenApi") != null);
    if (installed) RegisterOrders(orders);
}

[System.Runtime.CompilerServices.MethodImpl(
    System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
static void RegisterOrders(CustomUIWindow orders) =>
    SecondScreen.SecondScreenApi.Register(orders, SecondScreen.WindowPlacement.PreferSecondary);
```

可在创建窗口时执行一次检查。已安装且启用 API 时，即使副屏暂时不可用也照常注册，由宿主处理后续切换。
