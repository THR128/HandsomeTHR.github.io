# 手柄当鼠标（GamepadMouse）

把 Xbox 手柄（以及多数其它手柄）当鼠标用的 Windows 小工具。左手柄移动光标、右手柄滚轮、按键映射成鼠标键，映射和手感全部写在 `config.json` 里。

单文件 exe，不依赖 .NET 运行时安装以外的任何东西，也不需要 DSH、Steam 或任何驱动。

## 快速开始

1. 双击 `dist\GamepadMouse.exe`（首次会在旁边生成 `config.json`）。
2. 手柄连上，窗口里出现「已连接 …」就可以用了。
3. 退出：手柄 `Start` 按住 0.8 秒，或按 `Ctrl+C`。

想要开机自启，就把这个 exe 的快捷方式丢进 `shell:startup`。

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

按住 A 不放就是拖拽；按住 B 同理。`config.json` 的 `bindings` 里可以换成任意键名。

## 命令行参数

| 参数 | 说明 |
| --- | --- |
| （无） | 开始工作 |
| `--list` | 列出后端和当前连接的手柄 |
| `--monitor` | 监视模式：实时打印摇杆数值和按键，排查映射用 |
| `--selftest` | 自检：结构体、光标注入、死区、滚轮、按键路由、配置读写 |
| `--write-config` | 只生成/覆盖默认配置文件然后退出 |
| `--config <路径>` | 指定配置文件（默认 exe 同目录 `config.json`） |
| `--backend auto\|xinput\|winmm` | 固定后端；`auto` 先 XInput，找不到再 WinMM |
| `--device <n>` | 指定 XInput 槽位 / WinMM 设备号，`-1` 自动 |
| `--sensitivity <x>` | 起始灵敏度倍率 |
| `--speed <n>` | 满杆速度，像素/秒 |
| `--poll-hz <n>` | 轮询频率，默认 200 |
| `--seconds <n>` | 跑 N 秒自动退出（验收用） |
| `--dry-run` | 真机跑但不动鼠标，只打日志 |
| `-h`, `--help` | 帮助 |

## 配置文件

```json
{
  "backend": "auto",          // auto | xinput | winmm
  "deviceIndex": -1,          // -1 自动；否则指定槽位/设备号
  "pollHz": 200,              // 轮询频率，越高越跟手也越费 CPU

  "deadzone": 0.18,           // 左摇杆死区，0~1，越大越不容易被漂移带跑
  "curve": 1.8,               // 响应曲线指数：1 = 线性，越大越"轻推慢、推满快"
  "maxSpeed": 1600,           // 满杆速度（像素/秒）
  "sensitivity": 1.0,         // 起始灵敏度倍率（运行时用 LB/RB 临时调）
  "sensitivityStep": 0.25,
  "sensitivityMin": 0.25,
  "sensitivityMax": 4.0,
  "invertMoveX": false,
  "invertMoveY": false,

  "scrollDeadzone": 0.3,      // 右摇杆死区
  "scrollRate": 5.0,          // 满杆滚轮格数/秒
  "invertScrollX": false,
  "invertScrollY": false,

  "doubleClickMs": 40,        // 双击两次点击的间隔
  "exitHoldMs": 800,          // Start 按住多久退出，0 = 一按就退

  "winmmFlipY": true,         // WinMM 轴向下为正，翻成"上为正"
  "winmmAxes": {              // WinMM 后端拿哪根轴当什么
    "moveX": "X", "moveY": "Y", "scrollX": "Z", "scrollY": "R"
  },

  "bindings": {
    "leftClick": "A",
    "rightClick": "B",
    "doubleClick": "X",
    "middleClick": "Y",
    "sensitivityDown": "LB",
    "sensitivityUp": "RB",
    "pause": "Back",
    "exit": "Start"
  }
}
```

配置里写错类型不会崩，会在启动时给一行「[提示]」并回退默认值；写了不认识的键也会提示，方便抓拼写错误。

### 键名

- XInput：`A` `B` `X` `Y` `LB` `RB` `LSB` `RSB` `BACK`（别名 VIEW/SELECT）`START`（别名 MENU）`DPADUP` `DPADDOWN` `DPADLEFT` `DPADRIGHT` `LT` `RT`（扳机超过阈值算按下）
- WinMM：`B1`…`B32`（对应第 1~32 个按钮），`POVUP` `POVDOWN` `POVLEFT` `POVRIGHT`
- 大小写、下划线、横线、空格都不敏感：`left_shoulder` = `LEFTSHOULDER` = `LB`

绑定点（`bindings` 的 8 个值）都能换成上面任意键名；填 `""` 或 `"none"` 表示禁用该功能。

## 换别的手柄

两条后端：

- **XInput**：Xbox 360 / One / Series，以及任何以 XInput 模式出现的手柄（8BitDo 的 X 模式、DS4Windows 映射后的 DS4 等）。左摇杆、右摇杆、扳机、16 个按钮都在。
- **WinMM**（`winmm.dll` 的 joystick 兼容层）：DirectInput 类手柄，比如 PS4/PS5 原生模式、Switch Pro、杂牌 USB 手柄。Windows 会给它注册成 joystick 设备，WinMM 负责解析 HID 描述符，所以不用自己啃原始报文。

`backend: "auto"` 时先试 XInput，没有就试 WinMM；运行中掉线会自动重连换后端。

新接一个手柄先跑：

```
GamepadMouse.exe --monitor --seconds 30
```

然后动左摇杆、右摇杆、按每个键，看打印出来的名字。`pkt` 是 XInput 的数据包序号：**它不动就说明手柄状态根本没在刷新**（没连上、休眠、或者碰上的是一台合成/虚拟手柄），这时候再看轴也没意义。

有的机器上会有一个 `XBOX Synthetic Gamepad Bus`（设备实例形如 `SWD\SYNTHETICGAMEPADENUM\SYNTHETICGAMEPAD0`）：它让 XInput 报"已连接"，但读数永远不变。真手柄如果落在别的槽位，用 `--device <n>` 或 `deviceIndex` 指过去。启动时如果有多个槽位在线，工具会直接把槽位号列出来提醒你。

WinMM 手柄如果发现动左摇杆时是别的轴在变（不同型号轴序不一样），改 `winmmAxes` 里的 `moveX`/`moveY`/`scrollX`/`scrollY` 去对：

| 轴名 | `JOYINFOEX` 字段 |
| --- | --- |
| `X` / `Y` | `dwXpos` / `dwYpos` |
| `Z` / `R` / `U` / `V` | `dwZpos` / `dwRpos` / `dwUpos` / `dwVpos` |

方向反了就翻 `invertMoveY` / `invertScrollY` / `winmmFlipY`。

## 手感怎么调

- **太飘 / 有漂移** → 调大 `deadzone`（0.2~0.25）。
- **慢速时太糙** → 调大 `curve`（2.0~2.5），轻推更细。
- **整体太慢 / 太快** → 调 `maxSpeed`，或运行时用 LB/RB 临时加减灵敏度。
- **滚轮太猛** → 调小 `scrollRate`（3 左右）。

## 已知限制

- 有些游戏用原始输入（Raw Input）读鼠标状态，这类游戏里模拟鼠标可能不生效；本工具是给桌面操作用的。
- 以管理员身份运行的窗口（UAC 提权）收不到普通权限进程的模拟输入，需要把本工具也用管理员身份跑。
- 别用 `taskkill /F` 干掉它：正按着鼠标键时强杀，那个键会卡在按下状态（正常用 `Start` / `Ctrl+C` 退出会先松键）。真卡住了就重新跑起来按一下再正常退出，或按一次物理鼠标键。
- WinMM 后端只有 6 根轴、32 个按钮，看不到扳机压力值；手柄的陀螺仪、触摸板之类一律不支持。
- 合成/虚拟手柄（`SYNTHETICGAMEPAD`）会占 XInput 槽位并一直报"已连接"，用 `--monitor` 看 `pkt` 是否变化来分辨，必要时 `--device` 指定槽位。
- 光标用 `SetCursorPos` 绝对定位（不吃系统指针加速，移动量可预期）；按键和滚轮走 `SendInput`。

## 自检

```
GamepadMouse.exe --selftest
```

覆盖结构体尺寸、真实光标注入（做完会还原光标位置）、死区、滚轮、按键路由、配置读写。手柄插没插都能跑。

## 目录

```
gamepad-mouse/
  src/            C# 源码（Api/Json/Config/Pads/Mouse/Pointer/ButtonRouter/SelfTest/Program）
  build.ps1       编译脚本（调 .NET Framework 自带 csc）
  build.cmd       双击版构建（绕过执行策略）
  dist/           GamepadMouse.exe + 运行生成的 config.json
  config.example.json
```

重新编译：双击 `build.cmd`，或

```
powershell -ExecutionPolicy Bypass -File build.ps1
```

需要 .NET Framework 4（Win10/11 自带）。不想用了直接删目录即可，不写注册表、不装服务。
