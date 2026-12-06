# 实施状态

更新日期：2026-12-06

已建立 Unity 6000.6.4f1 / URP 工程源文件。Unity 的资源导入、测试与构建在独立的 Windows 原生副本中执行，源码仓库只保留受控的 `Assets`、`Packages`、`ProjectSettings`；两者由 `scripts/Invoke-Unity.ps1` 同步。原先的 WSL 源码入口已不再使用，当前仓库直接位于 Windows 本地盘。

## 已实现的代码

- 60 Hz 的纯 C# 战斗核心：四方向、准备与提交、格挡、完美格挡、反击、假动作、体力、破防、硬直、有限输入缓冲和同时命中。
- 人类与电脑共用命令队列；基础 AI 使用延迟公共观察、操作抖动、固定随机种子和时序日志。
- 手柄、键鼠、纯鼠标三套输入，独立设备绑定、鼠标姿态手势和指针管理。
- PvP 分屏、PvE 全屏、模式选择、准备、倒计时、三局两胜、结算、重开、暂停及设备断线处理。
- 程序化训练场、固定站位人形、世界剑与本人视角剑、动作反馈、基础音效和手柄震动。
- Unity 场景/Prefab/配置生成工具、Windows 构建入口与自动化验证脚本。

第一版将布局、场景表现和 HUD 放在 `Combat.Runtime` 内，控制器统一接线；核心与 AI 仍为独立、无 Unity 引用的程序集。后续资源替换时可进一步拆分表现程序集。

## 验证记录

- Windows Unity 自带 .NET SDK 已成功运行第一批 34 项战斗与 AI 回归检查。
- Windows Unity `6000.6.4f1` 已完成实际工程导入和 C# 编译。
- EditMode：**36 项通过，0 项失败**。覆盖方向映射、格挡时序、资源消耗、假动作、反击、输入缓冲、同时命中、回合规则及 AI 延迟。
- PlayMode：**3 项通过，0 项失败**。使用虚拟设备验证双手柄独立绑定与输入、固定站位、纯鼠标进攻与暂停、混合输入以及模式切换后的相机和监听器数量。
- Windows x64 开发版已成功构建。实际启动后自动捕获了 **1280×720** 的模式菜单、PvE 和 PvP 分屏画面，并正常退出。
- 实际运行日志未出现脚本异常或输入状态断言。URP 在启动时会提示未使用的景深 / 投影后处理着色器被裁剪；当前相机关闭后处理，已检查其基础渲染正常。
- 两个实体手柄、不同 DPI 鼠标、连续人类对战、实际音频/震动体验和目标分辨率性能仍需 Windows 实机验收。

报告位于 `Reports/EditMode.xml`、`Reports/PlayMode.xml`、`Reports/Build.log` 和 `Reports/Player.log`，预览位于 `Reports/Preview/menu.png`、`pve.png`、`pvp.png`。这些是本地生成产物，不提交版本控制。

## 2026-12-06 环境迁移复核

仓库从 WSL 迁移到 Windows 本地盘后做了一次环境复核，结论如下。

- 源码工作区与 Windows 副本的受控文件一致：`Assets`、`Packages`、`ProjectSettings` 共 108 个文件，无缺失、无多余；仅 `DuelLit.mat`、`HumanPlayerRig.prefab`、`ProjectVersion.txt` 三个文件因 Unity 重新序列化而内容不同，属预期。
- 核心回归检查在 Unity 自带 .NET SDK 下重跑：**36 项通过，0 项失败**（耗时约 3 秒）。该检查不依赖 Unity 许可。
- Unity 批处理首次复跑失败：编辑器启动时报 `No valid Unity Editor license found` 并以退出码 198 结束。原个人版授权签发于 2026-10-12、最后刷新 2026-11-11，已过期。2026-12-06 通过 Unity Hub 登录刷新后，新授权有效期至 2027-01-05。
- 许可恢复后按 `-Action Validate` 重跑完整链路，**全部通过**：Prepare、EditMode（36 项）、PlayMode（3 项）、Windows 构建，总计约 74 秒。构建日志输出 `Windows build created: C:\Projects\attack_defense_demo\Builds\Windows`。
- 随后执行 `-Action Capture`，新构建正常启动并在 **1280×720** 下重新捕获模式菜单、PvE 与 PvP 分屏画面后自行退出。
- 同步脚本的镜像归属标记已改为当前源码路径；此前记录的 WSL 来源会使脚本拒绝运行。
- 顺带修复脚本缺陷：测试失败或 Unity 无法启动时，旧的结果 XML 会被预先删除，导致一次失败运行抹掉上一次通过的证据。现在改为重命名为 `<Step>.previous.xml` 保留；退出码 198 会直接给出许可提示。

## 2026-12-06 人物表现：接入绑定骑士模型

按 [人物表现升级方案](character_art_plan.md) 的免费路线，用 KayKit Adventurers（CC0）替换了程序化 primitive 身体。

- 模型导入到 `Assets/_Game/Resources/KayKit/`，运行时由 `DuelWorld` 加载；找不到模型时自动回退到原有 primitive 身体，场景不依赖预制体引用。
- 模型自带 76 段动画。四个攻击方向映射到 `1H_Melee_Attack_Chop`（上）、`Slice_Diagonal`（左）、`Slice_Horizontal`（右）、`Stab`（中）；`Idle`、`Blocking`、`Block_Hit`、`Hit_A`、`Hit_B`、`Death_A` 覆盖其余阶段。
- 动画**由战斗核心按归一化时间驱动**：`Animator.speed = 0` 配合每帧 `Play(hash, 0, t)`，`t` 由 `PhaseProgress` 计算。18 Tick 前摇和 4 Tick 有效帧不会被动画片段自身的时长带偏。准备阶段停留在攻击片段的前段，因此四个方向仍然有可读的持剑姿态。
- 自动适配：按包围盒把身体（排除手持长剑）缩放到 1.78 m 并把脚底对齐锚点，避免模型原生比例把画面糊满。
- 相机下俯 9°，对手头部不再顶满画面中部。
- 两个角色用材质色偏区分阵营（P1 偏青、P2 偏橙）。
- 已知遗留：第一人称武器与手套仍是程序化 primitive，与世界模型有明显质感落差，是下一步的主要工作。

回归：`-Action Validate` 全绿，EditMode 36 项、PlayMode 3 项、Windows 构建全部通过，Player 日志无异常。

顺带修掉一个 Unity 陷阱：`GetComponent<Animator>() ?? AddComponent<Animator>()` 中 `GetComponent` 返回的伪空引用不会被 `??` 识别，随后解引用抛出 `MissingComponentException`，使 `DuelWorld` 构造中断、PlayMode 三个用例全部在 SetUp 失败。现已改为显式 `== null` 判断。

## 已处理的问题

- 场景重载与模式切换时，共享的 Input Actions 可能保留旧的运行时状态，产生输入状态断言。现在每个人类玩家拥有独立的运行时输入资源，UI 指针也使用独立资源，并随所属对象销毁。
- 无图形界面的 PlayMode 测试没有聚焦的 Game View，鼠标事件未进入玩家输入循环。测试显式设置编辑器输入路由，并在结束后恢复正常设置；纯鼠标进攻与暂停验证已通过。
- Windows 实际画面检查发现 HUD 标签与生命条重叠，已调整布局间距。

当前交付为程序化美术与动作的首版原型。M0–M5 的功能已实现，M6 已提供基础表现与 Windows 构建；实体输入、视觉接触帧精修和性能验收尚未全部完成。

## 启动位置

- 源码工程：`W:\Projects\3dgame\attack_defense_demo\UnityProject`
- Windows 运行副本：`C:\Projects\attack_defense_demo\UnityProject`（含 `Library`）
- 场景：`Assets/_Game/Scenes/Duel.unity`
- 配置：`Assets/_Game/Configs/DuelSettings.asset`
- 构建目标：`C:\Projects\attack_defense_demo\Builds\Windows\FixedDuel.exe`
- 操作和运行脚本：[README](../README.md)
