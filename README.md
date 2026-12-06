# Fixed Duel — Unity 6 固定站位剑斗

本地 PvP 与基础 PvE 的可玩原型。双方位置固定，以方向选择、格挡时机、体力和假动作展开对抗。

工程版本：Unity **6000.6.4f1**；URP **17.6.0**；Input System **1.20.0**。

## 打开与运行

在 Windows Unity Hub 中添加 `UnityProject` 目录，打开 `Assets/_Game/Scenes/Duel.unity`，点击 Play。首次导入后，编辑器会自动生成缺失的场景、玩家 Prefab、材质与配置；也可通过菜单 **Fixed Duel > Prepare Project** 手动生成。

当前源码工作区就是仓库根目录，Unity 在独立的 Windows 副本中执行导入、测试与构建，缓存和产物都不进入版本控制：

```text
W:\Projects\3dgame\attack_defense_demo      # 源码仓库（UnityProject/ 是受控工程源）
C:\Projects\attack_defense_demo             # Windows 运行副本（Library、Builds、Reports）
```

在仓库根目录用 PowerShell 调用同步与批处理脚本，不再需要 WSL：

```powershell
# 同步到 Windows 副本、生成工程资源
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Invoke-Unity.ps1 -Action Prepare

# 完整验证：生成工程、EditMode、PlayMode、Windows 构建
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Invoke-Unity.ps1 -Action Validate

# 单独运行测试或构建
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Invoke-Unity.ps1 -Action EditMode
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Invoke-Unity.ps1 -Action PlayMode
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Invoke-Unity.ps1 -Action Build

# 打开 Windows 侧 Unity 图形编辑器
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Invoke-Unity.ps1 -Action Open

# 启动已构建的游戏，自动保存菜单、PvE 和 PvP 预览后退出
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Invoke-Unity.ps1 -Action Capture
```

批处理运行要求 Unity 许可有效；许可过期时 Unity 会以退出码 198 结束并提示 `No valid Unity Editor license found`，需要打开 Unity Hub 登录刷新后再重试。`scripts/unity.sh` 只是 WSL 下的等价包装，非 WSL 环境请直接调用 PowerShell 脚本。

可用 `-WindowsRoot` 和 `-EditorPath` 指定其他目录。脚本仅同步受控的 `Assets`、`Packages`、`ProjectSettings`，将 Unity 生成的 `.meta`、场景、锁文件和报告带回源码目录，`Library` 留在 Windows 副本。目标目录若已存在但不属于本工程，会被拒绝覆盖：删除该目录，或删除其中的 `.fixed-duel-mirror.json` 以接管它。

Windows 构建输出位于 `C:\Projects\attack_defense_demo\Builds\Windows\FixedDuel.exe`，初始窗口为 1280×720，可以调整窗口大小。源代码工作副本的自动化报告保存在忽略版本控制的 `Reports/`。

可以直接双击该可执行文件游玩，无需打开编辑器。分发时保留同目录的 `FixedDuel_Data`、`MonoBleedingEdge` 和运行库；不能只复制 `.exe`。

## 对战模式

- **PvE**：一名人类玩家与基础电脑对手对战，默认全屏。人类可用手柄、键鼠或纯鼠标。
- **PvP**：两个第一人称画面分屏。支持双手柄、手柄 + 键鼠、手柄 + 纯鼠标。

启动后选择模式，再绑定操作设备。手柄按 Start / A 加入，键鼠或纯鼠标点击相应按钮加入。每个人类玩家分别确认准备，倒计时后开始对战。三局两胜，回合限时 120 秒；同 Tick 双败或同生命超时为平局，本回合重赛。

一套鼠标只分配给一个玩家，双鼠标 PvP 不在当前范围内。

## 操作

| 操作 | 手柄 | 键鼠 | 纯鼠标 |
| --- | --- | --- | --- |
| 方向 | 右摇杆 | 移动鼠标或 W/A/D/S | 移动鼠标 |
| 攻击 | 按住 RT 准备，松开提交 | 按住左键准备，松开提交 | 同键鼠 |
| 格挡 | 按住 LT | 按住右键 | 同键鼠 |
| 取消假动作 | LB | Q 或中键 | 中键 |
| 暂停 | Start | Esc | 滚轮向上 |
| 确认准备/继续 | A | Enter 或点击按钮 | 点击按钮 |

向上、向左、向右选择挥砍，向下选择突刺。方向均以自己的视角为准；敌人从左侧出剑，你需要在自己的右侧防御。方向提示已进行这个映射。

战斗中鼠标锁定，只选择姿态，不移动相机。准备时可以变向；提交攻击后方向锁定，必须等待后摇。持续格挡不恢复体力，普通格挡成本高于攻击。命中前短时间内正确按下格挡会产生完美格挡与反击机会。取消假动作不退还已经支付的攻击体力。

设备断开或失去窗口焦点时自动暂停。暂停菜单可开启调试信息，显示状态、Tick 与 AI 反应时间链。

暂停后，手柄 A 继续、B 返回模式选择；键鼠使用 Enter / Esc 继续或点击菜单，纯鼠标点击菜单按钮。

## 配置和验证

通过 `Assets/_Game/Configs/DuelSettings.asset` 调整战斗参数、AI 行为、鼠标灵敏度与回合时间；战斗配置在回合开始时复制。

电脑最低观察延迟为 12 Tick（200 ms），定期决策后再附加 0–3 Tick 操作抖动。它只看到延迟后的公开动作，通过与人类相同的命令和战斗核心行动；没有直接指定伤害、瞬间换防或强制完美格挡的接口。

独立的核心回归检查不需要 Unity 场景或 NuGet 包：

```powershell
# 有系统级 .NET SDK 时
dotnet run --project Tools/CoreChecks/CoreChecks.csproj --configuration Release

# 未安装系统级 SDK 时，用 Unity 自带的 SDK（本机已装 Unity 6000.6.4f1）
& 'C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Data\DotNetSdk\dotnet.exe' run --project Tools\CoreChecks\CoreChecks.csproj --configuration Release
```

核心检查不依赖 Unity 许可，Unity 无法启动时仍可运行。Unity 中也可以通过 **Window > General > Test Runner** 执行 EditMode 和 PlayMode 测试。

已通过 Windows Unity 的 36 项 EditMode 与 3 项 PlayMode 测试，并成功构建、启动 Windows 版本。2026-12-06 在新 Windows 工作区用 `-Action Validate` 完整复跑了 Prepare、EditMode、PlayMode 与构建，全部通过；核心回归检查同样 36 项全通过。预览检查输出位于 `Reports/Preview/`；它使用虚拟手柄运行 PvE / PvP，不能替代实体设备和手感验收。

角色已换成 KayKit Adventurers 的绑定骑士模型（CC0，位于 `UnityProject/Assets/_Game/Resources/KayKit/`），自带 76 段动画，由战斗核心按归一化时间驱动。第一人称武器、手臂姿态、场景和音效仍为程序化占位资源。自动化验证结果及实机验收范围见 [实施状态](docs/implementation_status.md)，完整设计见 [总体方案](docs/overall_plan.md)，人物表现升级的取舍与后续见 [人物表现升级方案](docs/character_art_plan.md)，回合制对战重做方案见 [回合制架势剑斗](docs/turn_based_duel_plan.md)。

