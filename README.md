# 北境酒馆登录器

Windows 桌面登录器（.NET Framework 4.8 / WinForms），为 wow.0910.men 私人营地玩家提供：

- 游戏启动与线路选择、realmlist 自动修复
- 推荐插件一键安装/更新（清单 + SHA256 校验）
- 客户端补丁校验与自动安装
- 画质增强包、字体管理
- 账号云端同步（分设备备份，密码不落盘）

## 构建

图片素材以 base64 文本（`src/*.b64`）存放在仓库中，构建前先解码（GitHub Actions 已自动处理）：

```powershell
foreach ($f in 'NorthTavernIcon.png','app.ico','hero-dk.jpg') {
  [IO.File]::WriteAllBytes("src/$f", [Convert]::FromBase64String((Get-Content "src/$f.b64" -Raw)))
}
dotnet build src/launcher.csproj -c Release
# 产物：src/bin/Release/net48/北境酒馆登录器.exe
```

GitHub Actions（`.github/workflows/build.yml`）在 Windows runner 上构建并上传产物，可在 Actions 页下载。

官方发布版下载：https://wow.0910.men （下载页）。登录器无代码签名证书（证书收费较高，个人项目承担不了），Windows Defender 可能误报为木马，属误报；介意的话可自行从源码构建。

## Code signing policy

Free code signing provided by SignPath.io, certificate by SignPath Foundation. See [CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md). Application pending; current releases are unsigned.

## 配置说明

源码中的服务器地址为占位符 `your-server.example.com`，自建部署时请替换为自己的服务器域名；官方发布版使用 wow.0910.men 的服务地址。

## 许可证

MIT，见 [LICENSE](LICENSE)。界面图片素材版权归原作者所有，不在 MIT 授权范围内。
