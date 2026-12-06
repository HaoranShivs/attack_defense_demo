# 人物表现升级方案

日期：2026-12-06
状态：待决策

本文记录"让人物看起来更精致"的候选路线、成本和技术约束。结论先行：**先做一轮零依赖的程序化改造，再决定是否投入资源替换模型与动画**，因为前者的成果在后者中依然有效，而后者是本次升级里真正的成本所在。

## 1. 现状（代码层事实）

`DuelWorld.cs` 中的角色与武器全部由 Unity 内置 primitive 拼成：

- 角色约 13 个 primitive：胶囊躯干、立方腰带、球体头盔、立方面甲、圆柱护颈、两条腿、两只靴，以及每侧两段手臂。
- 长剑 4 个 primitive：立方剑刃、护手、握柄、球形剑首。
- 第一人称另有一套：剑 + 手套 + 袖口两个胶囊，位于 10/11 层，关闭阴影。
- 材质全部是 `Universal Render Pipeline/Lit` 的纯色实例，只设置 BaseColor、Metallic、Smoothness，**没有贴图、法线、AO**。
- 动作**没有 Animator**：`Render()` 每帧按 `FighterPhase` 和阶段进度对 4 个持剑姿态做插值，手臂用 `Bone()` 在肩、肘、手之间拉胶囊。
- 相机构图：高度 1.55 m，FOV 68，对手距离 1.8 m。

表现层整体位于 `Combat.Runtime`，规则核心 `Combat.Core` 不引用 Unity。这意味着**换模型和换动画不会触碰战斗规则**，风险可控。

## 2. "不够精致"的三个独立来源

| 来源 | 现状 | 改善代价 |
| --- | --- | --- |
| 轮廓 | 胶囊躯干 + 球体头盔，缺少肩甲、披风、衣摆、护手等剪影元素 | 低（程序化也能改善）/ 中（换模型） |
| 材质 | 纯色、无贴图、无 roughness 变化，金属和布料除色相外无区别 | 低 |
| 运动 | 程序化插值，无惯性、无预备动作、无受击回弹 | 高（需要动画资产） |

第一人称分屏里，玩家大部分时间盯着对手的躯干、双臂和剑。**这三样是收益最高的投入点**，腿和脚几乎不影响观感。

## 3. 候选资源

价格均为查证时点的商店价，实际以结算页为准。

### 3.1 免费路线

| 资源 | 内容 | 许可 | 链接 |
| --- | --- | --- | --- |
| KayKit Adventurers | 5 个已绑定并带基础动画的低多边形角色，含剑、盾等 25+ 配件 | CC0，商用免署名 | [kaylousberg.com](https://kaylousberg.com/game-assets/characters-adventurers) |
| KayKit Character Animations | 161 段人形动画，含近战、格挡、双手武器 | CC0 | [kaylousberg.com](https://kaylousberg.com/game-assets/character-animations) |
| Mixamo | 2000+ 段动捕动画 + 自动绑定，含挥砍、格挡、受击 | Adobe 账号免费，可商用 | [mixamo.com](https://www.mixamo.com) |

优点是完全零成本、许可干净、动画现成。缺点是风格偏卡通低多边形，与本作"写实长刀对决"的气质有落差。

### 3.2 写实角色模型

| 资源 | 内容 | 价格 | 链接 |
| --- | --- | --- | --- |
| Modular Knights | 模块化中世纪骑士，含多种甲片、头盔、材质变体，5.7 GB | 约 $90（原价 $180，现五折） | [Asset Store](https://assetstore.unity.com/packages/3d/characters/humanoids/fantasy/modular-knights-331098) |
| POLYGON Knights | 5 个低多边形骑士/士兵，URP，风格化 | 约 $30–40 | [Asset Store](https://assetstore.unity.com/packages/3d/environments/fantasy/polygon-knights-pack-art-by-synty-83694) |
| Knight Templar Collection | 写实模块化骑士，Humanoid，URP/HDRP 全兼容 | 以商店页为准 | [Asset Store](https://assetstore.unity.com/packages/3d/characters/humanoids/fantasy/knight-templar-collection-350950) |

注意：Synty 的骑士包**不含动画**，只提供 Mecanim 骨架，动画需要另配。

### 3.3 长刀战斗动画

| 资源 | 内容 | 价格 | 链接 |
| --- | --- | --- | --- |
| MC Longsword Vol.1 | 182 段 HEMA 长刀动捕：架势、挥砍、格挡、反击 | $89.99 | [Asset Store](https://assetstore.unity.com/packages/3d/animations/mc-longsword-vol-1-believable-3d-animations-by-mocap-central-337190) |
| MC Longsword Vol.2 | 300+ 段，含 Ox / Side 架势、成对终结技、受击反馈 | $153.99 | [Asset Store](https://assetstore.unity.com/packages/3d/animations/mc-longsword-vol-2-believable-3d-animations-by-mocap-central-362498) |

这套动画的动作语汇（德式长剑术、上下段架势、格挡反击）**与本作的四方向攻防设计高度吻合**，是目前最贴题的资源。

### 3.4 第一人称专项

| 资源 | 内容 | 价格 | 链接 |
| --- | --- | --- | --- |
| Katana Animation Pack（第一/第三人称同步） | 101 段 Humanoid 动画，同名片段的长度与时序完全一致，提供第一人称与第三人称两套 | $34.99 | [Asset Store](https://assetstore.unity.com/packages/3d/animations/katana-animation-pack-first-person-and-third-person-synced-417234) |

这是目前少见的**明确保证第一人称与第三人称同帧**的资源，直接对应本作"本人视角手臂与对手看到的身体必须一致"的固有风险。代价是它以武士刀为主题。

### 3.5 AI 生成

| 平台 | 能力 | 成本 |
| --- | --- | --- |
| Tripo | 文/图生模型，自动绑骨，骨骼命名兼容 Mixamo / Unity / Unreal / VRM，有 Unity Bridge 插件 | 免费档为非商用授权，上线需 Pro |
| Meshy | 文/图生模型，支持导出后接 Mixamo 绑定 | 订阅制 |

[Tripo 自动绑定文档](https://developers.tripo3d.com/en/models/rig)

适合需要**独特造型**（例如两人风格截然不同的甲胄）而现成包都不合意的情况。拓扑与 UV 仍需人工检查，动画不会随模型一起来。

> 已排除：Ready Player Me 的公开服务已于 2026-01-31 停止（被 Netflix 收购后并入自有平台），不再可用。

## 4. 两条实施路线

### 路线 A：程序化精致化（1–2 天，零新增依赖）

保留现有骨架与姿态逻辑，只改 `DuelWorld.cs`：

1. **补剪影**：加肩甲、护手、衣摆/披风、腰带扣、头盔面甲开孔；把球体头盔换成带檐与面甲切角的组合体。
2. **换剑**：把 4 个 primitive 换成带倒角、血槽和渐缩刃身的网格，剑柄与护手单独材质。
3. **材质分级**：钢（高金属度、低粗糙度）、皮革（无金属度、中粗糙度）、布料（无金属度、高粗糙度），并加入程序化生成的法线细节。
4. **光照与后处理**：目前两台相机都关闭了后处理（`renderPostProcessing = false`）。开启轻量的 Tonemapping + 轻微 Vignette，调整方向光与补光，让金属的高光有层次。
5. **姿态微调**：给插值加缓动与少量过冲，让出招和收招不显得机械。

风险极低：不引入 Animator，不改变核心时序，不动第一人称分层，现有 36 项 EditMode 与核验流程不受影响。

### 路线 B：换模型 + 换动画（1–2 周）

1. 采购角色模型与长刀动画（例：Modular Knights + MC Longsword Vol.1，约 $180）。
2. 建立 Humanoid Avatar，为每个角色挂 Animator，按 `FighterPhase` 与 `Direction` 做状态映射。
3. **动画由核心 Tick 驱动**：不做独立计时，每 Tick 用归一化进度设置动画播放位置（见 §5）。
4. 第一人称手臂单独一套模型与动作，保持 10/11 层与关闭阴影。
5. 逐条校准视觉接触帧与逻辑命中 Tick。

## 5. 技术风险与约束

1. **动画时序必须服从核心。** 前摇 18 Tick、有效 4 Tick、后摇 24 Tick 是规则的一部分。用动画片段自身的长度去驱动判定会直接破坏格挡与完美格挡窗口。正确做法是每 Tick 按 `PhaseProgress` 设置动画的归一化时间，让画面跟随逻辑，而不是反过来。
2. **第一人称与第三人称必须同源。** 本人看到的手臂和对手看到的身体必须来自同一状态与同一 Tick。这是 [总体方案](overall_plan.md) §8.4 已列出的风险，也是 §3.4 那套同步动画的价值所在。
3. **分层与剔除。** 现有 8/9（世界身体）、10/11（本人视角）四个层与各相机的 Culling Mask 必须保持，否则对手会看到你的第一人称手臂。
4. **关闭 root motion。** 角色根节点固定在锚点上，任何动画位移都必须被禁用；现有代码每次渲染都会把根节点强制归位，这层保险要保留。
5. **性能。** 分屏要同时渲染两个视角。写实模型（数万三角面 + 4K 贴图）在 1080p 双屏下需要重新测帧率，这是 [验证清单](overall_plan.md) §12.2 里的既有验收项。

## 6. 建议

**先走路线 A，用 1–2 天拿到可对比的画面，再决定是否为路线 B 付费。**

理由：

- 路线 A 的全部成果（材质分级、剪影、光照、姿态缓动）在换成正式模型后依然要保留，不是白做。
- 路线 A 不引入 Animator，不触碰时序，出问题也只会是画面问题，不影响已经跑通的验证闭环。
- 路线 B 的真实成本不是 $180 的素材费，而是状态机接线、时序对齐和接触帧校准的工作量。在没有确认最终美术风格之前，这笔投入容易返工。

如果确定直接进入路线 B，建议的组合是 **Modular Knights + MC Longsword Vol.1**；若更看重第一/第三人称一致性而可以接受武士刀主题，则把动画换成 **Katana FP/TP Synced**（$34.99，成本更低且天然解决视角一致问题）。

## 7. 实施记录（2026-12-06，免费路线）

已采用 KayKit Adventurers（CC0）完成模型与动画替换，零成本验证了"免费资源能否带来明显提升"这个问题。

实际落地内容：

- `Knight.fbx` 导入到 `Assets/_Game/Resources/KayKit/`，运行时加载，primitive 身体保留为回退路径。
- 76 段动画中挑出 10 段建立 AnimatorController：四个方向的攻击各一段，加 `Idle`、`Blocking`、`Block_Hit`、`Hit_A`、`Hit_B`、`Death_A`。
- 动画由核心 Tick 按归一化时间驱动（`speed = 0` + 逐帧 `Play`），而不是让 Animator 自由播放。
- 自动缩放到 1.78 m 并对齐脚底；相机下俯 9° 改善构图。

结论：**免费路线的视觉提升是明显的**——头盔、面部、披风、护手、甲片和真实剑模取代了胶囊体，攻击、格挡、受击、倒地都有对应动作。代价是风格从"写实剑斗"变成"卡通化骑士"，比例是大头身。

未完成的部分按影响排序：

1. **第一人称武器与手臂**仍是 primitive，与世界模型质感差距最大，也是最该先补的。
2. 场景（灰盒训练场）与角色风格不统一，二者需要一个统一方向。
3. 材质与光照未做分级，金属、皮革、布料的粗糙度差异未体现。
4. 若改走写实路线，模型与动画都要换（Modular Knights + MC Longsword），本次的状态机与时间驱动逻辑可以完整复用。
