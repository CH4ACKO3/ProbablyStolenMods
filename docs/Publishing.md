# 发布副屏面板

首次连接 Steam 时，用有发布权限的账号在专用 SteamCMD 客户端登录并完成 Steam Guard。将账号名设为 GitHub 仓库 `steam-workshop` 环境的 `STEAM_USERNAME`，将该 SteamCMD 的 `config/config.vdf` 的 Base64 编码设为 `STEAM_CONFIG_VDF_BASE64`。`STEAM_SESSION_KEY` 使用独立随机密钥。运行 Actions 中的 **Build and release → Run workflow → verify-steam** 验证登录。刷新种子会话时同时轮换会话密钥。

推送 main 时构建和校验安装包。发布前同步修改 source/SecondScreen.csproj、manifest.xml 和 releases/版本号.md。推送相应版本标签（例如 v0.3.3）会创建 GitHub Release，并将同一份构建产物上传工坊。封面、介绍、更新说明随版本更新。

首次上传会预留 workshop-bootstrap 标签，获得 Steam 条目 ID 后保存为 workshop-item-ID 标签。以后每个版本更新同一个条目。首次发布可能需要所有者在 Steam 网页上接受工坊协议。如果首次上传中断且只有 bootstrap 标签，先检查 Steam 账号的工坊条目。若已创建，将实际 ID 绑定为 workshop-item-ID 标签并重跑失败任务。确认没有创建条目后，才删除 bootstrap 标签并重试。

本地使用 PowerShell 7 运行 `./Tools/Build.ps1 -GameDir '游戏目录'`。CI 通过 BUILD_REFERENCES_KEY 解密 .ci/references.bin。更新游戏引用时，通过环境变量提供 32 字节 Base64 密钥，用 Tools/References.ps1 -Mode Seal 指定新版本的 Managed 目录，并同步仓库密钥。
