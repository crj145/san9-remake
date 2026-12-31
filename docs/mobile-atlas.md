# Android 横屏离线图鉴

Android 安装包同时提供完整回合客户端和离线图鉴回退。导入离线图鉴所需的 26 个 S9 源文件时使用移动图鉴；选择桌面转换器生成的完整内容 ZIP 后，同一安装包进入正式开局、地图、命令与回合运行时。两种入口都完全离线，面向 Mate 60 的 HarmonyOS 4.2 Android 兼容环境。

## 首次导入

需要用户自有的 26 个文件：

- `M_MsgPK.s9`
- `D_Sce001.S9` 至 `D_Sce020.S9`
- `G_LLand.s9`
- `P_Land_S.s9`、`P_Land_N.s9`、`P_Land_A.s9`、`P_Land_W.s9`

手机界面提供两种入口。可以一次多选上述 26 个 S9 文件，也可以把它们放在一个 ZIP 的任意子目录中，只选该 ZIP；ZIP 内无关文件会忽略，缺少或重复的目标文件会拒绝。文件选择使用 Android 原生文件对话框，不要求全盘存储权限，也不要求 APK 所在位置可写。

导入先在 `user://content/mobile-atlas/.staging-*` 复制并解析全部文件。校验通过后才移动到 `generations/` 下的新代号，再原子替换 `active.json`。在清单替换前取消、缺文件、损坏记录或解析失败不会替换上一个可用代号，当前画面继续使用旧数据；清单替换后界面完成切换到已验证的新代号。启动读取活动代号并核对每个文件的长度和 SHA-256。存档、设置与内容代号相互独立。

桌面可用 `--mobile-atlas` 单独打开同一界面，便于在准备 ZIP 后检查布局和文件选择；默认桌面游戏仍进入原来的内容包流程。

## 完整游戏内容

桌面使用登记版原版目录运行 `prepare-content` 生成 `local/generated/content`。将该目录的 `catalog.json`、`shared/` 和 `scenarios/` 置于 ZIP 根目录，命名为 `San9_Android_Content.zip` 后传到手机。首轮不带音视频的完整内容约 274 MB，含 20 个正式剧本、共享规则、人物、地理与纹理。

Android 首次没有 `catalog.json` 时会在启动后打开原生文件选择器。选择完整内容 ZIP 后，客户端通过 Godot 文件访问层把包流式复制到私有暂存区，再解包并校验顶层结构；共享目录和剧本先移动，`catalog.json` 最后发布。发布成功后同一次启动进入正式游戏，后续启动直接使用内容根。取消选择仍进入离线图鉴，已有 `mobile-atlas/`、存档和设置不会被替换。导入不需要全盘存储权限。
完整游戏在 Android 上使用 175% 触控尺寸和 160% 字体：常用 HUD 按钮、内政/右键/情报菜单行高和主要文字同步放大，并沿右边缘与底边缘重新定位；右侧部队列表放大后移到按钮列左侧，名单行背景和命令菜单底板连续绘制。巡察、内政和情报共用的武将/目标选择目录使用 36 px 行高、约 26 px 单元格文字、每页 10 行和加宽列，分页与确认按钮同步放大。桌面布局保持原尺寸。

## 界面与触控

顶部选择 20 个剧本之一，并可切换春、夏、秋、冬。地图用原版索引地形与该季色表计算平均色和共享顶点高差后绘制；城镇、港口、关隘和区域建筑是独立位置符号，未加载原版建筑或部队美术。

侧栏提供据点、武将、势力三页。据点列出城池、港口、关隘和区域建筑及在任人员，城池显示驻军、耐久、人口和治安原值；武将显示身份、势力、驻地与统率、武力、智力、政治，并支持简体或繁体名称搜索；势力显示旗下据点、驻军合计、资金、军粮和信望。点条目会把地图移动到相应位置。

轻触地图选择据点或格子。单指拖动平移，双指以两指中点缩放；长按打开上下文菜单。拖动阈值、双指切换和全部抬起前的抑制由共享 `MapTouchController` 管理，原桌面中键、右键和滚轮绑定保持可用。Android 战略界面在目标选择时长按可取消，并另显示“取消”按钮。

Android 导出固定传感器横屏，并启用边到边布局。按钮、列表和地图命中使用 `DisplayServer.GetDisplaySafeArea()` 投影到逻辑画布后的矩形，避开系统栏与挖孔。桌面和无头运行不改变窗口尺寸策略。

## 构建与实机检查

工程使用 Godot .NET 4.7.2 和 `ExportRelease`。桌面与测试保持 `net10.0`，官方 Android 预构建模板对应的移动发布条件目标为 `net9.0`，因此 csproj 与服务项目按 `GodotTargetPlatform=android` 切换目标框架。`MobileAtlasSourceService` 只在定义 `SAN9_EXPORT_IMPORTER` 的正式导出配置中引用导入器，开发构建显示“解析器不可用”。

Android 导出预设名为 `Android ARM64`，只包含 `arm64-v8a`，开启状态栏与导航栏的沉浸隐藏，并保留边到边挖孔安全区。构建使用 Godot .NET 4.7.2、JDK 17、Platform 35、Build-Tools 35.0.1、官方 4.7.2 Android 发布模板和 v1.522 霞鹜文楷字体。字体 SHA-256 为 `7ff485f8c27ed74109bf3929849756017c443330ed8d0821487e38dad3bd2591`，由 `tools/setup-release.ps1` 固定；Android 模板由 Godot 编辑器配置提供，不沿用桌面模板清单。发布签名使用本地生成的个人测试密钥，密钥与密码留在忽略目录，不写进仓库。配置完成后执行 `tools/export-client.ps1 -Platform android -GodotPath <Godot .NET 4.7.2>`。

本轮已成功导出并签名 `local/generated/export/android-arm64/San9R.apk`，大小为 112,674,789 字节，SHA-256 为 `1ad6df5149a9b6be00cfb50d7812c9f2dcb17280e000b194604caab5eabada15`。APK 校验确认包含 `San9.Client.Godot.dll`、.NET 9 托管发布、导入器、GodotSharp、OpenCC、字体、`libgodot_android.so` 和 Mono ARM64 运行库，没有其他 ABI。清单声明用户横屏、`arm64-v8a`、最低 API 24，没有申请网络或存储权限。ADB 未发现已连接设备，因此尚未安装到 Mate 60，也没有用模拟器替代实机验收。

## 静态验证

新增用例覆盖：

- `MapTouchControllerTests`：点击、拖动阈值、长按、双指中点变换、抬指不误令与取消。
- `SafeAreaGeometryTests`：Mate 60 横向像素内缩到逻辑画布及异常输入。
- `MobileAtlasPackageStoreTests`：ZIP 导入、活动清单、哈希回读、失败保留旧版本、缺文件和取消清理。
- `ClientOptionsTests`：`--mobile-atlas` 与内容包、验证模式互斥。
- `ScenarioMapTests`：简繁姓名搜索别名及移动图鉴复用的地图与名册读取入口。

本轮实际执行通过 Client Godot 相关 41 项、Importer `ScenarioMapTests` 10 项、Application JSON 与编辑器工作区 35 项、Content 场景与模组 86 项。另用本地自有游戏文件执行了一次临时 ExportRelease 集成烟雾测试，解析 20 个剧本、40,000 格地图并生成 3072 像素宽地形底图，测试源码随后移除。Mate 60 上的原生文件选择、安全区、触控和暂停恢复仍需连接设备后验收。
