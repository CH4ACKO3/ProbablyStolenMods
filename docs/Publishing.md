# 发布副屏面板

## 首次连接 Steam

1. 在本机 PowerShell 7 中运行 `./Tools/StartWorkshopLogin.ps1`。使用有发布权限的 Steam 账号登录，并在 SteamCMD 或手机上完成 Steam Guard 验证。脚本使用单独的 SteamCMD 目录，并将登录名配置为本仓库的环境密钥。
2. 在同一个 PowerShell 中运行下面两行，将刚创建的发布会话授权给本仓库，并启动登录检查。命令通过标准输入传送会话，不在终端打印其内容。

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("$env:LOCALAPPDATA/SecondScreenPanels/SteamCMD/config/config.vdf")) | gh secret set STEAM_CONFIG_VDF_BASE64 -R CH4ACKO3/SecondScreenPanels --env steam-workshop
if ($LASTEXITCODE -eq 0) { gh workflow run release.yml -R CH4ACKO3/SecondScreenPanels --ref main -f operation=verify-steam }
```

3. 在 [Actions](https://github.com/CH4ACKO3/SecondScreenPanels/actions/workflows/release.yml) 打开这次手动运行，确认 Steam 登录成功。这个检查不会上传工坊文件。环境中的 STEAM_SESSION_KEY 用于加密刷新后的会话。以后更新种子登录时也要轮换此密钥。

## 版本发布

推送 main 时构建和校验安装包。发布前同步修改 source/SecondScreen.csproj、manifest.xml 和 releases/版本号.md。推送相应版本标签（例如 v0.3.3）会创建 GitHub Release，并将同一份构建产物上传工坊。封面、介绍、更新说明随版本更新。

首次上传会预留 workshop-bootstrap 标签，获得 Steam 条目 ID 后保存为 workshop-item-ID 标签。以后每个版本更新同一个条目。首次发布可能需要所有者在 Steam 网页上接受工坊协议。如果首次上传中断且只有 bootstrap 标签，先检查 Steam 账号的工坊条目。若已创建，将实际 ID 绑定为 workshop-item-ID 标签并重跑失败任务。确认没有创建条目后，才删除 bootstrap 标签并重试。

本地使用 PowerShell 7 运行 `./Tools/Build.ps1 -GameDir '游戏目录'`。CI 通过 BUILD_REFERENCES_KEY 解密 .ci/references.bin。更新游戏引用时，通过环境变量提供 32 字节 Base64 密钥，用 Tools/References.ps1 -Mode Seal 指定新版本的 Managed 目录，并同步仓库密钥。
