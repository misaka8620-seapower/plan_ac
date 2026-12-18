# plan_ac — AnchorChain 插件源代码

PLA & PLAN & PLAAF AnchorChain Expansion Pack（`StreamingAssets/plan_ac/`）随包发布的 5 个 AnchorChain 插件的源代码。

> 本仓库**只包含源代码**；内容包的数据文件（飞机 / 弹药 / 传感器 ini、模型、音效等）不在本仓库内。

| DLL | 源码目录 | 功能 |
|-----|----------|------|
| `KinematicRangeUncap.dll` | [`KinematicRangeUncap/`](KinematicRangeUncap/) | 动力学弹药射程放行：按弹药 ini `[KinematicRangeOverride]` 解除/改写运动学射程上限；并可修正无目标时的诱导阻力高度（默认关闭）。 |
| `ModernSensorsMod.dll` | [`ModernSensors/`](ModernSensors/) | 现代传感器：导引头 LPI、雷达 LPI、MAWS 告警、DIRCM 红外对抗。 |
| `SecondThrustMod.dll` | [`SecondThrustMod/`](SecondThrustMod/) | 导弹二段推力：接管导弹续航推力计算，并在第二段点火时生成点火特效。 |
| `SubAmmunitionMod.dll` | [`SubAmmunitionMod/`](SubAmmunitionMod/) | 子弹药扩展：子母弹布撤/投放、声呐浮标、航路点释放等（接口与参数见 mod 包内 `read me/`）。 |
| `WobbleStageControl.dll` | [`WobbleStageControl/`](WobbleStageControl/) | 按飞行阶段启用/禁用导弹摆动（水平 / 垂直 / 视觉摆动），配置在 DLL 同目录 `WobbleStageControl.cfg`（首次运行自动生成）。 |

## 依赖 Requirements

- 正版 [Sea Power](https://store.steampowered.com/app/1286220/) 游戏本体
- 游戏目录内的 BepInEx 与 Harmony（`BepInEx/core/0Harmony.dll`）
- [AnchorChain](https://steamcommunity.com/sharedfiles/filedetails/?id=3380210757) 模组框架（创意工坊 id `3380210757`），插件通过它加载

## 安装 Installation

将编译好的 DLL 放入：

```
Sea Power_Data/StreamingAssets/plan_ac/
```

## 构建 Building

需要 .NET SDK 8.0 或更新版本。

本仓库的 `.csproj` 默认按 Steam 标准安装路径查找游戏：

```
C:\Program Files (x86)\Steam\steamapps\common\Sea Power
```

如果游戏装在其他位置，请在**仓库根目录**创建 `Directory.Build.props`（已加入 `.gitignore`，不会被提交）：

```xml
<Project>
  <PropertyGroup>
    <SeaPowerDir>D:\SteamLibrary\steamapps\common\Sea Power</SeaPowerDir>
    <AnchorChainDir>D:\SteamLibrary\steamapps\workshop\content\1286220\3380210757</AnchorChainDir>
  </PropertyGroup>
</Project>
```

也可以改用环境变量 `SeaPowerDir` / `AnchorChainDir`，或命令行 `-p:SeaPowerDir=...`。

编译（Release 产物在 `<工程>/bin/Release/`）：

```bash
dotnet build KinematicRangeUncap/KinematicRangeUncap.csproj -c Release
dotnet build ModernSensors/ModernSensorsMod.csproj           -c Release
dotnet build SecondThrustMod/SecondThrustMod.csproj          -c Release
dotnet build SubAmmunitionMod/SubAmmunitionMod.csproj        -c Release
dotnet build WobbleStageControl/WobbleStageControl.csproj    -c Release
```

> `ModernSensors` 的工程禁用了 `AppendTargetFrameworkToOutputPath`，产物在 `ModernSensors/bin/Release/ModernSensorsMod.dll`。
> 想直接输出到游戏目录时，可加 `-p:OutputPath="<游戏目录>\Sea Power_Data\StreamingAssets\plan_ac\"`。

## 许可 License

[MIT](LICENSE)
