# 架构

工程采用少量明确的模块，保留已验证的游戏实现。结构整理的目标是减少新增技能时修改菜单和存档的次数，使资源归属及宿主适配入口可直接查到。

## 调用关系

~~~mermaid
flowchart TD
    Plugin[LilyPlugin] --> Resources[LilyRuntimeResources]
    Plugin --> Loader[LilyLoader]
    Loader --> Lily[LilyActor]
    Loader --> Menu[SpiritMenu]
    Input[原生输入 / SpiritBindings] --> Bridge[SpiritMenu.Combat]
    Menu --> Bridge
    Bridge --> Runtime[SpiritRuntime]
    Runtime --> Catalog[SpiritCatalog]
    Runtime --> Actors[各技能执行器]
    Runtime --> Loadout[SpiritLoadout]
    Menu --> Profiles[SpiritMenu.Persistence]
    Profiles --> Codec[SpiritProfileCodec]
    Profiles --> Store[SpiritProfileStore]
    Codec --> Loadout
    Actors --> Presentation[动作 / 粒子 / 音效 / 宿主碰撞]
~~~

## 模块边界

SpiritLoadout 不依赖 Unity，负责两组装备、技能共用次数、冷却和施放提交。资源只在执行器接受请求之后扣除。SpiritCatalog 集中声明 16 个技能的参数和旧 XML 次数字段映射；旧技能 ID 和中文名称保留。

SpiritRuntime 拥有技能组件，处理施放许可、技能并用、取消、预热及持久召唤物回收。施放使用显式 slot 参数。技能的逐帧动作、命中窗口和原作数据留在各自 Spirits 目录。

SpiritMenu 负责休息点界面与会话。Integration 中的部分保留现有原生补丁需要的方法签名，按既有顺序转发输入。诊断读取的技能组件以只读视图暴露，组件实际由 SpiritRuntime 持有。此兼容层避免同时重写战斗系统与宿主 Hook。

SpiritProfileCodec 在独立的临时模型上验证旧存档，再提交给当前装备模型。SpiritProfileStore 只读写文件，延续 .new 临时文件和 .bak 备份的替换方式。界面文案、存档槽识别和异常文件禁止覆盖策略由 Integration 层协调。相较旧实现，损坏文件不会只恢复一部分次数。

LilyRuntimeResources 明确记录资源清理顺序；CleanupSequence 记录单个模块的清理失败并继续后续模块。场景内技能取消仍由各执行器的既有生命周期处理。

## 编译顺序也是兼容约束

C# 部分类的字段初始化顺序受源码编译顺序影响。单纯移动目录会改变该顺序，并改变编译器生成的闭包成员编号。build/SourceOrder.props 固定已有文件的编译顺序，新文件在这些文件之后加入。不能按新目录名重新排序这个清单。

build/StagePlugin.targets 只在显式 StagePlugin=true 时复制资源，并拒绝将暂存目标设置到 GameDir 下。构建不执行正式安装。

## 保留的实现

Spine 原文件移到 Vendor/Spine。各技能的原有粒子执行器、素材参数和动作代码保持独立；它们包含已验证的细节差异，不适合在本次目录整理时统一。公开配置字段和插件标识也保留，避免影响已有配置及玩家存档。
