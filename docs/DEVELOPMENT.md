# Lily in Hallownest · 源码与开发

将莉莉和灵体战斗接入《空洞骑士》的非官方模组。当前开发分支整理代码结构，行为基线为 2026.12.12 已发布版。运行期沿用原来的插件标识、配置键、技能 ID 和版本 1 的 XML 存档。

## 开发文档

- [架构与模块边界](docs/ARCHITECTURE.md)
- [行为兼容与核对方法](docs/COMPATIBILITY.md)
- [旧文件到新目录的映射](docs/source-layout.json)
- [开发约定](CONTRIBUTING.md)

## 构建

需要 .NET 10 SDK、支持版本游戏的托管程序集、BepInEx 编译引用，以及本地取得的美术、音频和着色器资源。资源保留原来的相对位置：src/LilyMod/skin、项目旁的着色器包、工程根目录的 el_eleine 和 el_umbral。源码历史不收录原始游戏资源或个人存档。

    ./scripts/Build.ps1 -GamePath 'D:/Games/Hollow Knight'

只编译，输出 src/LilyMod/bin/Release/LilyMod.dll。若需要组装隔离测试资源：

    ./scripts/Build.ps1 -GamePath 'D:/Games/Hollow Knight' -StagePath 'D:/Builds/LilyMod'

-DotNet 可指定 SDK 的 dotnet.exe。暂存目录必须在游戏安装目录之外。正式安装、升级和回滚使用已验证的发行版安装器。

## 测试

逻辑测试需要 .NET 8 SDK/运行时。资源采样测试还需要上述本地骨架，net472 测试在 Windows 的 .NET Framework 中执行。

    ./scripts/Test.ps1

脚本运行现有 14 个测试工程和新增的架构测试。各工程的中间文件与输出位于 artifacts/tests，彼此隔离。构建产物、原始资源、个人配置和日志不进入源码历史。

游戏内验证使用隔离的 QA 游戏副本与专用存档目录。外部 QA 工具和历史证据保留在原工作区，其位置与哈希记在交接笔记中。

## 源码目录

| 目录 | 职责 |
| --- | --- |
| Core | 装备、冷却、技能定义和旧槽位迁移 |
| Runtime | 施放许可、技能组件归属与调度 |
| Integration / Host | 原生游戏接口、输入转接与兼容入口 |
| Persistence | XML 格式和原子文件替换 |
| UI / Input | 菜单、HUD、鼠标与改键 |
| Characters / Spirits | 莉莉与各灵体的动作、战斗和表现 |
| Presentation / Audio | 共享表现、粒子通知和音频支持 |
| Lifecycle | 有序的资源清理 |
| Vendor | 保持原内容的 Spine 运行库 |
| build / scripts / tests | 构建约束、统一入口与测试 |

## 边界

架构整理不构成原作渲染与宿主物理逐像素等价的证明。已验收的粒子执行器继续隔离，避免合并时改变各技能的数据语义。公开发布仍使用原来的正式包；结构整理候选通过验证后另行处理安装和发行。


> 源码状态：此目录是当前开发分支的源码快照，行为基线为 2026.12.12。它与 Release 中的 2026.12.15 Windows 发布包不保证逐文件同源；发布包仍以 Release 资产为准。

