# ModScanner 离线宿主

共用 Scanner 校验入口。源码提交到仓库；`bin/`、`obj/` 不提交。

```powershell
dotnet build .\tools\modscan\scan.csproj -c Release
.\tools\modscan\bin\Release\net8.0\scan.exe `
  "F:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed" `
  ".\BetterItemInteraction\releases\BetterItemInteraction-1.6.0"
```

参数依次为游戏 `Managed` 目录和待扫描的 Mod 包目录。通过标准：`Refused=False` 且无 HardFlags。
