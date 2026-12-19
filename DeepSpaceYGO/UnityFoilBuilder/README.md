# DeepSpaceYGO Unity Foil Builder

用 **Unity 2021.3.45f2（Built-in RP）** 打包自定义 UI Foil Shader 为 `ygo_foil.bundle`（`UnityFS`），供 Mod 运行时通过 `ModHelper.LoadModAssetBundle` 加载。

## 前置

1. 安装 [Unity Hub](https://unity.com/download) 与 **Unity Editor 2021.3.45f2**（与游戏本体一致）。
2. 本机构建探测：若未安装该版本，Mod 会自动回退到 CPU/uGUI 叠层，不会白屏。

## 打开与打包

1. Unity Hub → **Add** → 选择本目录：
   `DeepSpaceYGO/UnityFoilBuilder`
2. 用 **2021.3.45f2** 打开工程（首次会生成 `.meta`）。
3. 菜单：**Tools → DeepSpaceYGO → Build Foil AssetBundle**
4. 成功后自动写出：
   `DeepSpaceYGO/Assets/Bundles/ygo_foil.bundle`
5. 再在 Mod 工程执行 `dotnet build -c Release`；若 bundle 存在，会随包拷到：
   `Mods/deep_space_ygo/ygo_foil.bundle`

## 内容

| 路径 | 说明 |
|---|---|
| `Assets/Shaders/YgoFoilUI.shader` | `Shader "DeepSpaceYGO/YgoFoilUI"`，兼容 uGUI Mask / RectMask2D |
| `Assets/Editor/BuildYgoFoilBundle.cs` | 一键打包菜单 |
| `Assets/Materials/YgoFoilMat.mat` | 构建时自动生成并打进 bundle |

## 运行时参数（由 `YgoFoilFx` 写入）

- `_Rank`：0~7
- `_Tilt.xy`：鼠标相对卡中心归一化倾斜，限制在 ±1
- `_TimeParam`：自动扫光 / 呼吸
- `_ArtRect` / `_NameRect`：卡图框与卡名栏（Unity UV，原点左下）
