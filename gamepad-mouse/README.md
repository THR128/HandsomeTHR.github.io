# 手柄当鼠标（GamepadMouse）

把 Xbox 手柄（以及多数其它手柄）当鼠标用的 Windows 小工具。**带图形界面**：点一下按钮、按一下手柄上的键就完成改键；死区、曲线、速度都能拖滑块调；还有一键「自动测漂移」，专门治摇杆自己飘的毛病。

单文件 exe，不依赖 .NET 运行时安装以外的任何东西，也不需要 DSH、Steam 或任何驱动。

## 快速开始

1. 双击 `dist\GamepadMouse.exe`，弹出主界面。
2. 手柄连上，左上角状态点变绿、显示「运行中」，直接就能用。
3. 不想用了点界面上的「暂停」，或者关掉窗口（默认缩到托盘，右下角图标双击能回来）。

开机自启：把 exe 的快捷方式丢进 `shell:startup`，参数加 `--start-minimized`，开机只进托盘不弹窗。

## 界面长什么样

```
┌ 手柄当鼠标 v1.4.1 ────────────────● 运行中 ┐
│ 状态：手柄 / 后端 / 实时输入 / 死区        │
│       游戏模式开关 + 判定状态               │
│ 按键映射：8 行，每行 [当前键] [改] [清空]   │
│ 手感：速度·滚轮·摇杆死区·滚轮死区·曲线      │
│      + 反转四开关 + [自动测漂移]            │
└ [暂停] [保存配置] [恢复默认] [打开配置] [远程…] ┘
```

- **改键**：点某行的「改」，按钮变成「按键…」，这时按手柄上任意一个键就绑上了（自动存盘）；再点一次是取消。点「清空」表示这个功能不要了。
- **调手感**：五个滑块，拖动立即生效，松手不用保存（点「保存配置」才写文件）。
- **自动测漂移**：点一下，界面提示「2 秒内别碰摇杆」，采样完自动按你的漂移量算死区并保存——见下面「漂移」。
- **状态栏**里「输入 0.08, -0.02 · 死区 18%」是实时读数，一眼看出漂移有没有被吃掉。
- 关闭窗口默认缩到托盘；托盘图标右键有「显示窗口 / 暂停·继续 / 退出」。

## 游戏模式

打游戏时手柄该老实点，别乱抢鼠标。开着游戏模式（默认开），工具会：

1. **自动探测**：前台是独占全屏（`SHQueryUserNotificationState` = 正在跑 D3D 全屏）→ 让路；
2. **无边框全屏**：前台窗口铺满整块显示器且没有标题栏 → 让路；
3. **游戏进程列表**：`gameMode.gameProcesses` 里点名的一律当游戏（哪怕窗口化）；
4. **忽略列表**：`gameMode.ignoreProcesses` 里点名的永远不当游戏（优先级最高）。

处于游戏模式时：松开所有鼠标键、光标完全不接管、状态点变黄、状态行显示「游戏中，手柄让路」。退出游戏自动恢复。

想确认现在判定成什么，跑：

```
GamepadMouse.exe --gamecheck
```

它会打印 `SHQueryUserNotificationState` 的值、前台进程名、是否全屏窗口、命中了哪条规则。误判了就这么处理：

- 看视频全屏被当成游戏 → 把 `chrome.exe` / `msedge.exe` / `firefox.exe` 加进 `ignoreProcesses`；
- 某个窗口化游戏没被识别 → 把它的 exe 名加进 `gameProcesses`（大小写不敏感）。

```json
"gameMode": {
  "enabled": true,
  "suppressDuringGame": true,        // false = 只提示不接管，游戏里也能用手柄当鼠标
  "detectD3DFullscreen": true,
  "detectBorderlessFullscreen": true,
  "gameProcesses": ["tslgame.exe"],
  "ignoreProcesses": ["explorer.exe", "GamepadMouse.exe", "chrome.exe"]
}
```

## 远程控制（Windows App / 远程桌面）

Windows App / 远程桌面（RDP）只转发键盘和鼠标，**不会把客户端的手柄透传给被控电脑**。所以用「本地读手柄 → 网络 → 目标会话注入鼠标」的桥接，同一个 exe 有两种角色。

### 同一台电脑：iPad 用 Windows App 控制这台（手柄也插在这台）

这台电脑上，Windows App 远程连接通常直接接管你原来的会话（同一个 session）。开机自启的那份工具就一直在那个会话里，手柄也插在这台机器上，所以**解锁之后直接用**，不需要额外配置。

卡点在锁屏：Windows 的锁屏 / 登录界面 / UAC 提示跑在 Winlogon 安全桌面上，普通用户权限的程序没法往里注入鼠标，所以锁屏上手柄只会触发系统自带的「手柄选中功能」。解决办法是装「锁屏接管」服务：

- 打开主界面右下角「远程…」，点 **「启用锁屏接管（需管理员）」**，UAC 点「是」。它安装系统服务 `GamepadMouseLock`（LocalSystem、开机自启），由服务在每个活动会话的 Winlogon 桌面养一个辅助进程。
- 辅助进程和普通实例共用同一份 `config.json`。普通实例（session 1 里的那个）把实时手柄状态送到 `127.0.0.1:（远程端口+1）`（默认 50506），辅助进程收到后在 Winlogon 桌面注入鼠标——锁屏、登录界面和 UAC 提示上都能用。没人送数据时辅助进程也会自己试着读手柄。
- 想关掉：再点一次「关闭锁屏接管」，卸载服务。日志在 `C:\ProgramData\GamepadMouse\lock.log`；生效时日志里会有「注入桌面切换：Default → Winlogon」，失败会写 `注入：...` 错误。

注意：Windows 11 自带的锁屏手柄导航（用摇杆/按键选中界面元素、输入 PIN）在系统层面仍然会响应手柄，和我们注入的鼠标可以同时生效。如果发现动作打架，就用系统里对应设置关掉手柄导航，或者只在锁屏用鼠标点屏幕键盘。

### 跨电脑：手柄在本地、控制另一台电脑

1. **被控电脑**上放一份 exe，运行 `GamepadMouse.exe --remote-recv`（或界面「远程…」→ 接收端）。首次会弹 Windows 防火墙，允许 TCP 50505 入站。
2. **本地电脑**运行 `GamepadMouse.exe --remote-send 192.168.1.50`（或界面「远程…」→ 发送端）。端口默认 50505，可加 `--remote-port` 或在地址里写 `IP:端口`。
3. 本地发送端**不会动本机鼠标**；远端收到后注入。跨网段需要端口映射，推荐在局域网或 VPN 里用。

远程协议只有 `127.0.0.1` 或显式配置的地址会连，默认不开放任何公网端口。`--remote-send`/`--remote-recv` 只是给当前配置的临时覆盖，点「保存并应用」才会写进 `config.json`。

## 默认映射

| 操作 | 手柄 |
| --- | --- |
| 移动光标 | 左摇杆 |
| 滚轮（上下/左右） | 右摇杆 |
| 左键 | A |
| 右键 | B |
| 双击 | X |
| 中键 | Y |
| 灵敏度 − / + | LB / RB |
| 暂停/恢复（顺手松开所有鼠标键） | Back |
| 退出（按住 0.8 秒） | Start |

按住 A 不放就是拖拽；按住 B 同理。以上全都能在界面上改，也能直接编辑 `config.json`。

## 漂移怎么处理

摇杆用久了会自己往一个方向偏，这是硬件老化，不是软件 bug。三层处理：

1. **死区**（`deadzone` / `scrollDeadzone`）：偏移量小于死区就当没动。默认 18% / 30%。
2. **自动测漂移**：界面上一键采样 2 秒，取这段时间里摇杆读数的最大偏移，按 `漂移 × 1.5 + 2%` 算新死区（滚轮 `× 1.5 + 5%`），并卡在 5%~50% 之间——上限是为了别把手柄调成「怎么推都不动」。
3. **实时读数**：状态栏一直显示当前输入值，死区不够就看得见。

真机漂到 20% 以上，靠死区已经不太行了，那是摇杆电位器该换了。

## 命令行

界面是默认入口；下面这些参数给脚本或排查用（输出走父控制台，重定向也能抓到）。

| 参数 | 说明 |
| --- | --- |
| （无）/ `--ui` | 打开图形界面 |
| `--start-minimized` | 启动后只驻留托盘，不弹窗口（开机自启用这个） |
| `--list` | 列出后端和当前连接的手柄 |
| `--monitor` | 监视模式：实时打印摇杆数值、按键、XInput 数据包序号 `pkt` |
| `--gamecheck` | 打印游戏模式的判定结果和依据（排查误判用） |
| `--remote-recv` | 远程桥接收端：在被控电脑上监听（默认端口 50505） |
| `--remote-send <host[:port]>` | 远程桥发送端：把本机手柄发给远端 |
| `--remote-port <n>` | 远程桥端口（默认 50505；锁屏辅助用端口+1） |
| `--lock-service install\|uninstall\|status\|log` | 安装 / 卸载 / 查看锁屏接管服务（需管理员） |
| `--selftest` | 自检：结构体、光标注入、死区、滚轮、按键路由、改键捕获、漂移校准、配置读写 |
| `--write-config` | 只生成/覆盖默认配置文件然后退出 |
| `--config <路径>` | 指定配置文件（默认 exe 同目录 `config.json`） |
| `--backend auto\|xinput\|winmm` | 固定后端；`auto` 先 XInput，找不到再 WinMM |
| `--device <n>` | 指定 XInput 槽位 / WinMM 设备号，`-1` 自动 |
| `--sensitivity <x>` / `--speed <n>` / `--poll-hz <n>` | 起始灵敏度 / 满杆速度 / 轮询频率 |
| `--seconds <n>` | 跑 N 秒自动退出（验收用） |
| `--dry-run` | 真机跑但不动鼠标，只看日志 |
| `-h`, `--help` | 帮助 |

## 配置文件

界面上的改动会写回 `config.json`；手改这个文件也行，重启界面生效。

```json
{
  "backend": "auto",
  "deviceIndex": -1,
  "pollHz": 200,

  "deadzone": 0.18,           // 左摇杆死区 0~0.95
  "curve": 1.8,               // 响应曲线：1 = 线性，越大越"轻推慢、推满快"
  "maxSpeed": 1600,           // 满杆速度（像素/秒）
  "sensitivity": 1.0,         // 起始灵敏度（运行时 LB/RB 可临时调）
  "sensitivityStep": 0.25,
  "sensitivityMin": 0.25,
  "sensitivityMax": 4.0,
  "invertMoveX": false,
  "invertMoveY": false,

  "scrollDeadzone": 0.3,
  "scrollRate": 5.0,          // 满杆滚轮格数/秒
  "invertScrollX": false,
  "invertScrollY": false,

  "doubleClickMs": 40,
  "exitHoldMs": 800,          // Start 按住多久退出，0 = 一按就退

  "winmmFlipY": true,
  "winmmAxes": { "moveX": "X", "moveY": "Y", "scrollX": "Z", "scrollY": "R" },

  "bindings": {
    "leftClick": "A", "rightClick": "B", "doubleClick": "X", "middleClick": "Y",
    "sensitivityDown": "LB", "sensitivityUp": "RB", "pause": "Back", "exit": "Start"
  },

  "gameMode": {
    "enabled": true,
    "suppressDuringGame": true,
    "detectD3DFullscreen": true,
    "detectBorderlessFullscreen": true,
    "gameProcesses": [],
    "ignoreProcesses": ["explorer.exe", "GamepadMouse.exe"]
  },

  "remoteMode": "off",        // off | send | recv
  "remoteHost": "",           // 发送端填接收端地址
  "remotePort": 50505,
  "autoRdpRelay": true        // 同一台电脑的远程桌面自动中继
}
```

写错类型不会崩：启动时给一行提示并回退默认值，不认识的键也会提示，方便抓拼写错误。

### 键名

- XInput：`A` `B` `X` `Y` `LB` `RB` `LSB` `RSB` `BACK`（别名 VIEW/SELECT）`START`（别名 MENU）`DPADUP` `DPADDOWN` `DPADLEFT` `DPADRIGHT` `LT` `RT`
- WinMM：`B1`…`B32`，`POVUP` `POVDOWN` `POVLEFT` `POVRIGHT`
- 大小写、下划线、横线、空格都不敏感；填 `""` 表示禁用

## 换别的手柄

- **XInput**：Xbox 360 / One / Series，以及任何以 XInput 模式出现的手柄（8BitDo 的 X 模式、DS4Windows 映射后的 DS4 等）。
- **WinMM**（`winmm.dll` 的 joystick 兼容层）：DirectInput 类手柄，PS4/PS5 原生模式、Switch Pro、杂牌 USB 手柄。HID 描述符交给 Windows 解析。

`backend: "auto"` 时先试 XInput，没有就试 WinMM；运行中掉线会自动重连换后端。

新接一个手柄先跑 `GamepadMouse.exe --monitor --seconds 30`，动一动看名字。`pkt` 是 XInput 数据包序号，**它不动说明手柄状态没刷新**（休眠，或者碰上的是合成/虚拟手柄）。WinMM 手柄轴序对不上就改 `winmmAxes`：

| 轴名 | `JOYINFOEX` 字段 |
| --- | --- |
| `X` / `Y` | `dwXpos` / `dwYpos` |
| `Z` / `R` / `U` / `V` | `dwZpos` / `dwRpos` / `dwUpos` / `dwVpos` |

方向反了翻 `invertMoveX/Y`、`invertScrollX/Y`、`winmmFlipY`。

## 手感怎么调

- **太飘 / 有漂移** → 摇杆死区加大，或直接点「自动测漂移」。
- **慢速时太糙** → 曲线加大（2.0~2.5），轻推更细。
- **整体太慢 / 太快** → 光标速度滑块，或运行时 LB/RB 临时加减。
- **滚轮太猛** → 滚轮速度调小（3 左右）。

## 已知限制

- 有些游戏用原始输入（Raw Input）读鼠标，这类游戏里模拟鼠标可能不生效；本工具是给桌面操作用的。
- 以管理员身份运行的窗口和 UAC 提示：普通权限进程注入不进去，装好「锁屏接管」服务后由 SYSTEM 辅助进程接管锁屏/UAC 桌面。
- 别用 `taskkill /F` 强杀：正按着鼠标键时强杀，那个键会卡在按下状态（正常退出会先松键）。
- WinMM 后端只有 6 根轴、32 个按钮，看不到扳机压力值；陀螺仪、触摸板不支持。
- 合成/虚拟手柄（`SYNTHETICGAMEPAD`）会占 XInput 槽位并一直报「已连接」，用 `--monitor` 看 `pkt` 分辨，必要时 `--device` 指定槽位。
- 光标用 `SetCursorPos` 绝对定位（不吃系统指针加速）；按键和滚轮走 `SendInput`。

## 自检

```
GamepadMouse.exe --selftest
```

覆盖结构体尺寸、真实光标注入（做完还原光标位置）、死区、滚轮、按键路由、改键捕获、漂移校准采样与建议值、配置读写。手柄插没插都能跑。

## 目录

```
gamepad-mouse/
  src/            C# 源码
    Api.cs         Win32 P/Invoke（XInput / WinMM / SendInput / 控制台）
    Config.cs      配置模型与 JSON 读写
    Json.cs        极简 JSON 解析
    Pads.cs        后端：XInput、WinMM、自动切换
    Mouse.cs       光标与按键注入
    Pointer.cs     摇杆 -> 光标/滚轮的数学（死区、曲线、累积）
    ButtonRouter.cs 绑定、边沿、灵敏度、暂停/退出
    Engine.cs      轮询线程 + 可离线喂数据的 Tick + 改键/校准
    MainForm.cs    WinForms 界面
    GameMode.cs    全屏/进程游戏检测
    Remote.cs      远程桥：协议 / 发送端 / 接收端
    RemoteDialog.cs 远程设置对话框（含锁屏接管服务开关）
    LockScreen.cs  锁屏接管：LocalSystem 服务 + Winlogon 桌面辅助进程
    SelfTest.cs    自检
    Program.cs     入口、命令行、控制台模式
  build.ps1       编译脚本（.NET Framework 自带 csc，GUI 子系统）
  build.cmd       双击版构建
  icon.ico        应用图标（16~256 多尺寸）
  design/         图标母图（1024px）
  tools/          make_icon_from_image.py 把方形母图转成 ico；make_icon.py 是手绘兜底版
  dist/           GamepadMouse.exe + config.json
  config.example.json
```

图标用的是豆包 Seedream（火山方舟 `doubao-seedream-5-0-pro`）生成的母图，`tools/make_icon_from_image.py` 负责转多尺寸 ico。

重新编译：双击 `build.cmd`，或 `powershell -ExecutionPolicy Bypass -File build.ps1`。需要 .NET Framework 4（Win10/11 自带）。不想用了直接删目录。默认不写注册表、不装服务；只有点过「启用锁屏接管」才会安装 `GamepadMouseLock` 服务，在「远程…」里可以卸载。
