# 从源码编译

普通玩家请用 [v4.0.0 发行包](https://github.com/jkl-bot/Sekiro-Haptic-Workshop/releases/tag/v4.0.0)。以下步骤用于审阅代码、修改工坊或构建自己的本地版本。

## 环境

- Windows 10 或 11 x64，有图形桌面。离线 UI 测试会用 WPF 在内存里渲染页面。
- Windows PowerShell 5.1、.NET Framework 4.8（含 Framework64 下的 `csc.exe` 和 WPF）。
- Visual Studio 2022 或 Build Tools，安装「使用 C++ 的桌面开发」、MSVC x64 工具和 Windows 10 或 11 SDK。构建脚本通过 `vswhere.exe` 定位工具链。

先浏览脚本，再在仓库根目录运行。使用普通用户权限。命令中的执行策略只用于这次 PowerShell 进程，仍会检查带网络来源标记的脚本。若从网页下载的源码 ZIP 受系统限制，可使用 Git 克隆。

```powershell
git clone https://github.com/jkl-bot/Sekiro-Haptic-Workshop.git
Set-Location Sekiro-Haptic-Workshop
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Build.ps1
```

基础构建不要求连接手柄、安装游戏或访问网络。输出在 `out/bin/`，包括工坊、运行时、原生输入模块、安装器、分享工具、测试程序和离线界面预览。该目录也有临时测试配置，请勿用于覆盖正在玩的版本。

## 核对发行包

把下载的 ZIP 和独立 INI 放在仓库的上一级目录。以下命令只读取文件，验证发布包的 SHA-256、19 项内容与清单，并比较其中的触感配置。

```powershell
$zip = '..\Sekiro-Haptic-Workshop-4.0.0-win-x64.zip'
$ini = '..\Sekiro-Haptic-Workshop-4.0.0-preset.ini'
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tests\Test-Package.ps1 -Zip $zip -Preset $ini -Published
```

## 生成本地完整包

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Build.ps1 -ReleaseZip $zip
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tests\Test-Package.ps1 -Zip .\out\Sekiro-Haptic-Workshop-local-win-x64.zip -Preset .\config\DualSense.ini
```

完整打包需提供原样下载的 4.0.0 ZIP。脚本先核对整包 SHA-256，仅从中提取动作差分、me3 的三个运行文件和两份许可。工坊、游戏端、输入模块、启动器、安装器与生成工具全部重新编译。配置来自 `config/`，说明来自 `docs/先读我.txt`。整理后的目录为 `out/SekiroWorkshop/`。请把生成的 ZIP 解压到单独目录再使用。

本地编译的可执行文件可能因编译器版本、构建时间等产生不同哈希。校验本地包时请省略 `-Published`。如果你已改动配置，导出时会统一名称与槽位，可省略 `-Preset` 后另行核对。

## 代码导览

| 位置 | 作用 |
| --- | --- |
| `src/Studio*.cs`、`src/Studio.xaml` | 页面、参数调整、手柄预览与配置选择 |
| `src/Grip.cs`、`src/VoiceCoils.cs`、`src/Sense*.cs` | 握把波形、USB 输出、扳机指令和动作调度 |
| `src/SekiroPS5.cpp`、`src/Pad*.cs`、`src/Sticks.cs` | 输入桥接、摇杆内死区、断连和前后台处理 |
| `src/Profiles.cs`、`src/LiveWorkshop.cs`、`src/WorkshopLink.cs` | 草稿、导入导出、游戏端接收和确认 |
| `src/Setup*`、`src/PrepareAssets.cs`、`src/ShareBundle.cs` | 安装、在玩家电脑上生成文件、按固定清单封装 |
| `tests/fixtures/`、`tests/presets/` | 动作标记用例与旧版参数回归用例 |
| `src/*Check.cs`、`src/RealParity.cs` | 离线模拟、故障处理、工坊与运行时输出比对 |

`Build.ps1` 会执行离线回放、输入与重连、配置热切换、WPF 界面和原生输入检查。`RealParity.exe` 直接从两个编译产物读取同一份配置，比对 24 个基础动作与 95 种变化的握把采样和 USB 指令。通过这些检查只能说明软件输出一致。握感仍受设备、连接方式和动作时序影响。

## 关于游戏文件

日常构建无需 Python 或解包游戏。仓库另附研究与制作差分时使用的脚本，供审阅动作映射和制作流程。

- `classify.py` 从固定版本的公开数据中推导攻击分类。仓库内的 `classification.csv` 只保留编号、类别和手里剑标记。
- `build.py`、`MoveBuild.py`、`SenseBuild.py`、`Pack.ps1`、`PackSense.ps1` 需要开发者本机的对应版本输入文件及工作目录。
- `BuildDelta.ps1` 和 `MakePatch.cs` 需要原始与目标文件配对。源码仓库没有这些游戏资源。完整包复用已校验的差分，首次安装仍会在玩家本机用自有游戏生成 7 个文件。

请避免提交个人配置、存档、日志、解包文件或编译输出。
