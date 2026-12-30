# plan_ac — AnchorChain Plugin Sources

[English](#english) | [中文](#中文)

## English

Source code of the 8 AnchorChain plugins shipped with **PLA & PLAN & PLAAF AnchorChain Expansion Pack** (`StreamingAssets/plan_ac/`).

> This repository contains **source code only**. The content-pack data files (aircraft / ammunition / sensor ini, models, sounds, etc.) are not included.

| DLL | Source folder | Features |
|-----|---------------|----------|
| `PlanAcManagerMod.dll` | [`PlanAcManager/`](PlanAcManager/) | Feature manager: a "PLA AC Pack" button on the main menu (top-right, left of AC Pack Settings) opens a panel to toggle each plan_ac plugin feature; saved in `persistentDataPath/Mods/PlanAC/features.ini`, applied live. |
| `KinematicRangeUncap.dll` | [`KinematicRangeUncap/`](KinematicRangeUncap/) | Kinematic range uncap: overrides/removes the kinematic max launch range via the `[KinematicRangeOverride]` section of the ammunition ini; optionally fixes the no-target induced-drag altitude (off by default). |
| `ModernSensorsMod.dll` | [`ModernSensors/`](ModernSensors/) | Modern sensors: seeker LPI, radar LPI, MAWS warning, DIRCM infrared countermeasures. |
| `SecondThrustMod.dll` | [`SecondThrustMod/`](SecondThrustMod/) | Second-stage thrust for missiles: takes over sustainer thrust calculation and spawns a second-stage ignition effect. |
| `SubAmmunitionMod.dll` | [`SubAmmunitionMod/`](SubAmmunitionMod/) | Submunition extension: cluster-munition dispensing, sonobuoy deployment, waypoint release, etc. (interfaces and parameters are documented in the mod pack's `read me/`). |
| `WobbleStageControl.dll` | [`WobbleStageControl/`](WobbleStageControl/) | Enables/disables missile wobble (horizontal / vertical / visual) per flight stage; configured in `WobbleStageControl.cfg` next to the DLL (auto-generated on first run). |
| `GroundModuleTargetMod.dll` | [`GroundModuleTarget/`](GroundModuleTarget/) | Ground module targeting: Ctrl+right-click a fixed ground unit with multiple modules on the tactical map to choose Auto attack or a specific module (air-to-ground bombs, missiles, rockets). |
| `ModBombPhysicsMod.dll` | [`ModBombPhysics/`](ModBombPhysics/) | Custom bomb flight physics via ammo ini `[ModBombPhysics]`: JDAM / JDAM-ER / JDAM-LR (rocket or jet powered gliding), MITL datalink retargeting, and release envelope (min/max range + dead zone) gating. |

### Requirements

- A legitimate copy of [Sea Power](https://store.steampowered.com/app/1286220/)
- The BepInEx and Harmony that ship with the game (`BepInEx/core/0Harmony.dll`)
- [AnchorChain](https://steamcommunity.com/sharedfiles/filedetails/?id=3380210757) mod framework (Workshop id `3380210757`); the plugins are loaded through it

### Installation

Copy the compiled DLLs into:

```
Sea Power_Data/StreamingAssets/plan_ac/
```

### Building

Requires .NET SDK 8.0 or newer.

The `.csproj` files look for the game under the standard Steam path:

```
C:\Program Files (x86)\Steam\steamapps\common\Sea Power
```

If the game is installed elsewhere, create a `Directory.Build.props` in the **repository root** (it is listed in `.gitignore` and will not be committed):

```xml
<Project>
  <PropertyGroup>
    <SeaPowerDir>D:\SteamLibrary\steamapps\common\Sea Power</SeaPowerDir>
    <AnchorChainDir>D:\SteamLibrary\steamapps\workshop\content\1286220\3380210757</AnchorChainDir>
  </PropertyGroup>
</Project>
```

You can also set the environment variables `SeaPowerDir` / `AnchorChainDir`, or pass `-p:SeaPowerDir=...` on the command line.

Build (Release output under `<project>/bin/Release/`):

```bash
dotnet build PlanAcManager/PlanAcManagerMod.csproj           -c Release
dotnet build KinematicRangeUncap/KinematicRangeUncap.csproj -c Release
dotnet build ModernSensors/ModernSensorsMod.csproj           -c Release
dotnet build SecondThrustMod/SecondThrustMod.csproj          -c Release
dotnet build SubAmmunitionMod/SubAmmunitionMod.csproj        -c Release
dotnet build WobbleStageControl/WobbleStageControl.csproj    -c Release
dotnet build GroundModuleTarget/GroundModuleTarget.csproj    -c Release
dotnet build ModBombPhysics/ModBombPhysics.csproj            -c Release
```

> `ModernSensors` disables `AppendTargetFrameworkToOutputPath`, so its output is `ModernSensors/bin/Release/ModernSensorsMod.dll`.
> To output directly into the game folder, add `-p:OutputPath="<game dir>\Sea Power_Data\StreamingAssets\plan_ac\"`.

### License

[MIT](LICENSE)

## 中文

**PLA & PLAN & PLAAF AnchorChain Expansion Pack**（`StreamingAssets/plan_ac/`）随包发布的 8 个 AnchorChain 插件的源代码。

> 本仓库**只包含源代码**；内容包的数据文件（飞机 / 弹药 / 传感器 ini、模型、音效等）不在本仓库内。

| DLL | 源码目录 | 功能 |
|-----|----------|------|
| `PlanAcManagerMod.dll` | [`PlanAcManager/`](PlanAcManager/) | 功能管理器：主菜单右上角「PLA AC Pack」按钮（在 AC Pack Settings 左侧），面板开关各 plan_ac 插件功能；配置存 `persistentDataPath/Mods/PlanAC/features.ini`，实时生效。 |
| `KinematicRangeUncap.dll` | [`KinematicRangeUncap/`](KinematicRangeUncap/) | 动力学弹药射程放行：按弹药 ini `[KinematicRangeOverride]` 解除/改写运动学射程上限；并可修正无目标时的诱导阻力高度（默认关闭）。 |
| `ModernSensorsMod.dll` | [`ModernSensors/`](ModernSensors/) | 现代传感器：导引头 LPI、雷达 LPI、MAWS 告警、DIRCM 红外对抗。 |
| `SecondThrustMod.dll` | [`SecondThrustMod/`](SecondThrustMod/) | 导弹二段推力：接管导弹续航推力计算，并在第二段点火时生成点火特效。 |
| `SubAmmunitionMod.dll` | [`SubAmmunitionMod/`](SubAmmunitionMod/) | 子弹药扩展：子母弹布撒/投放、声呐浮标、航路点释放等（接口与参数见 mod 包内 `read me/`）。 |
| `WobbleStageControl.dll` | [`WobbleStageControl/`](WobbleStageControl/) | 按飞行阶段启用/禁用导弹摆动（水平 / 垂直 / 视觉摆动），配置在 DLL 同目录 `WobbleStageControl.cfg`（首次运行自动生成）。 |
| `GroundModuleTargetMod.dll` | [`GroundModuleTarget/`](GroundModuleTarget/) | 地面模块打击：战术地图上 Ctrl+右键有多个模块的固定地面单位，弹出原版样式菜单，可选自动攻击或指定某个模块攻击（适用于对地炸弹、导弹、火箭弹）。 |
| `ModBombPhysicsMod.dll` | [`ModBombPhysics/`](ModBombPhysics/) | 炸弹物理扩展：弹药 ini `[ModBombPhysics]` 自定义 JDAM / JDAM-ER / JDAM-LR（火箭或喷气动力滑翔）、MITL 数据链改目标、投放包线（最近界/最远界/死区）限制。 |

### 依赖

- 正版 [Sea Power](https://store.steampowered.com/app/1286220/) 游戏本体
- 游戏目录内的 BepInEx 与 Harmony（`BepInEx/core/0Harmony.dll`）
- [AnchorChain](https://steamcommunity.com/sharedfiles/filedetails/?id=3380210757) 模组框架（创意工坊 id `3380210757`），插件通过它加载

### 安装

将编译好的 DLL 放入：

```
Sea Power_Data/StreamingAssets/plan_ac/
```

### 构建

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
dotnet build PlanAcManager/PlanAcManagerMod.csproj           -c Release
dotnet build KinematicRangeUncap/KinematicRangeUncap.csproj -c Release
dotnet build ModernSensors/ModernSensorsMod.csproj           -c Release
dotnet build SecondThrustMod/SecondThrustMod.csproj          -c Release
dotnet build SubAmmunitionMod/SubAmmunitionMod.csproj        -c Release
dotnet build WobbleStageControl/WobbleStageControl.csproj    -c Release
dotnet build GroundModuleTarget/GroundModuleTarget.csproj    -c Release
dotnet build ModBombPhysics/ModBombPhysics.csproj            -c Release
```

> `ModernSensors` 的工程禁用了 `AppendTargetFrameworkToOutputPath`，产物在 `ModernSensors/bin/Release/ModernSensorsMod.dll`。
> 想直接输出到游戏目录时，可加 `-p:OutputPath="<游戏目录>\Sea Power_Data\StreamingAssets\plan_ac\"`。

### 许可

[MIT](LICENSE)
