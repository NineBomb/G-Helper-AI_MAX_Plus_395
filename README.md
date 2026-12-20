# G-Helper for Ryzen AI MAX+ 395

> 针对 **AMD Ryzen AI MAX+ 395** 平台定制的 G-Helper 分支
> 测试机：**ASUS ROG Flow Z13 (2025) GZ302EA**

[![Upstream](https://img.shields.io/badge/upstream-seerge%2Fg--helper-blue)](https://github.com/seerge/g-helper)
[![License](https://img.shields.io/badge/license-GPL--3.0-green)](LICENSE)

---

## 这是什么

本项目是 [G-Helper](https://github.com/seerge/g-helper) 的定制分支，专注于 **Ryzen AI MAX+ 395**（Strix Halo / Radeon 8060S 核显）平台。

G-Helper 是一款轻量级的华硕笔记本控制工具，替代 Armoury Crate，功能几乎相同但资源占用小得多。本分支在原项目基础上，针对 AI MAX+ 395 的硬件特性做适配与增强。

**测试环境**

| 项目 | 规格 |
|---|---|
| 机器 | ASUS ROG Flow Z13 (2025) GZ302EA |
| CPU | AMD Ryzen AI MAX+ 395 |
| GPU | AMD Radeon 8060S (gfx1151 / Strix Halo) |
| 系统 | Windows 11 |
| 驱动 | AMD Adrenalin 26.7.1 |
| SMU | v2660.2.0 |
| PawnIO | 2.2.0 |

---

## 原项目信息

本项目基于 [seerge/g-helper](https://github.com/seerge/g-helper) 修改而来。

| 项目 | 说明 |
|---|---|
| 原项目 | [seerge/g-helper](https://github.com/seerge/g-helper) |
| 原作者 | Serge |
| 许可证 | GNU General Public License v3.0（见 [LICENSE](LICENSE)） |
| 起始提交 | `66576eaa` — 2023-02-16 |
| 本分支基点 | `ddece35f` — 2026-12-07 |

**原项目功能**（完整保留）：

- 性能模式切换（静音 / 均衡 / 增强）
- 风扇曲线自定义
- 功耗墙（PPT）调节
- 显卡模式切换（独显直连 / 混合模式 / 核显）
- 屏幕刷新率、面板功耗控制
- 键盘灯效、AniMe Matrix
- 电池充电上限
- 鼠标 / 触控板设置
- 更多功能详见 [原项目 README](https://github.com/seerge/g-helper/blob/main/docs/README.md)

**许可证说明**

本项目遵循 GPL-3.0，与原项目保持一致。修改后的源码同样以 GPL-3.0 发布。

---

## 本分支的改动

### 限制全部放开

软件侧不加任何限制，所有上限硬编码。有问题自己改源码。

| 项目 | 原值 | 本分支 | 位置 |
|---|---|---|---|
| SPL / sPPT / fPPT | 90W / 93W | **150W** | `AsusACPI.MaxTotal` |
| CPU PPT | 100W | **150W** | `AsusACPI.MaxCPU` |
| CPU 降压下限 | -40 | **-60** | `CpuInfo.MinCPUUV` |
| iGPU 降压下限 | -30 | **-50** | `CpuInfo.MinIGPUUV` |
| 温度墙（SMU） | 96 | **100** | `CpuInfo.DefaultTemp` |
| 温度墙（ACPI） | 97 | **100** | `AsusACPI.MaxCPUTemp` |

GZ302EA 在原代码里同时命中 `IsCPULight()`（90W）和 `IsZ1325()`（93W）两个分支，最终被压到 93W。本分支合并为一个分支并直接给到 150W。

### APU 功耗墙（新增）

原项目只能**读** APU slow limit（PM table `floats[6]`），没有写入接口。本分支补上了 setter。

| 项 | 说明 |
|---|---|
| 命令 | MP1 `0x23`（StrixHalo）/ `0x21`（Renoir） |
| 单位 | 毫瓦，与 `SetStapm` 一致 |
| 来源 | RyzenAdj `lib/api.c` 的 `set_apu_slow_limit()` |
| UI | 电源页「APU slow」滑块，范围 5 ~ 150W，默认 70W |

实测 `MP1 0x23 arg=0x7530`（30W）返回 `OK`，写入-读回一致。

**为什么单独一个方法**：`SetRyzenPower()` 只在 ACPI `PPT_APUA0` 不可用时才会被调用，而 GZ302EA 的 ACPI 路径可用，所以 SPL/sPPT 走 ACPI、根本不会进那个方法。APU 写入因此拆成独立的 `SetApuPower()`，放在 `SetPower()` 末尾，两条路径都会执行。

滑块值为 0 时不发送，保持 BIOS 默认的 70W 不受影响。

### GPU 降压（Curve Optimizer）

原项目的 GPU CO 实现有两个错误，本分支已修正：

| 问题 | 原实现 | 本分支 |
|---|---|---|
| 命令号 | PSMU `0xB7`（Strix Halo 返回 `0xFD` PREREQ） | PSMU `0x1F` |
| 参数编码 | `0x100000 - steps`（这是 MP1 CPU CO 的编码） | `((0x100000 if m<0 else 0) + m) & 0xFFFF` |
| 读回验证 | 无 | PSMU `0x20`（`GetGpuCo`） |

编码对照，PSMU 通道上两者结果完全不同：

| margin | 原编码 | 正确编码 |
|---|---|---|
| -20 | `0x100014` | `0xFFEC` |
| -26 | `0x10001A` | `0xFFE6` |

实测写入 `0xFFEC` 返回 `OK`，读回 `0xFFFFFFEC`（-20），闭环成立。

### ⚠️ 已知风险

**1. 不要在 GPU 满载时拖动 iGPU 降压滑块**

会黑屏或死机。实测三次崩溃全部发生在带载切换瞬间：

```
CO=-5  第 1 拍  CLK=600    切换瞬间崩溃
CO=-27 第 6 拍  CLK=1576   频率腰斩后崩溃
CO=-25 第 1 拍  CLK=637    切换瞬间崩溃（此时电压仍是 CO=0 的 0.9454V）
```

原因是电压曲线突变导致正在执行的运算出错，触发驱动保护性关停。改 CO 前让 GPU 空闲。

**2. 降压只在满频（约 2900 MHz）生效**

中频段几乎无效。实测 19 个 CO 值（-1 到 -19）在 2450 MHz 下电压极差仅 21.6 mV，无单调趋势。

**3. CO = -27 附近不稳定**

-26 实测稳定，-27 出现频率腰斩。滑块下限给到 -50 是解锁需要，实际安全边界在 -26 左右。

**4. 正 CO 值无效**

CO +10 到 +19 电压全部在 0.8501 ~ 0.8512 V，差值小于 1 mV。只有负向偏移生效。

**5. 硬件熔丝上限**

SMU 的 PBO 熔丝读数（PSMU `0x11` ~ `0x16`）：

| 项 | 熔丝值 |
|---|---|
| SPL / fPPT | 160 W |
| sPPT | 140 W |
| APU slow | 40 W |
| TDC VDD | 224 A |
| TDC SoC | 55 A |

本分支设的 150W 在熔丝范围内。但 PM table 里 TDC VDD 的实际写入上限是 **160 A**，比熔丝报的 224 A 更严。

**6. OC 模式在 BIOS 层锁定**

`0x82` 的 caps 恒为 `0xC6`（bit4 / bit17 为 0），`EnableOcMode`（PSMU `0x17` / MP1 `0x57`）返回 `CmdRejectedPrereq`。以下命令因此不可用：

- GPU 频率上限（PSMU `0xCA`）
- 固定 GPU 频率（PSMU `0x89`）
- 全核超频频率（PSMU `0x19` / MP1 `0x59`）

**7. 通道语义容易混淆**

同一命令号在两个通道含义完全不同，写错会写坏参数：

| 命令号 | PSMU | MP1 |
|---|---|---|
| `0x33` | sPPT（mW） | APU 壳温（°C） |
| `0x34` | APU slow（mW） | dGPU 壳温（°C） |

---

## 快速开始

### 下载

从 [Releases](https://github.com/NineBomb/G-Helper-AI_MAX_Plus_395/releases) 下载，两个包任选：

| 包 | 大小 | 说明 |
|---|---|---|
| `GHelper-portable.zip` | ~2 MB | 需要 .NET 10 Desktop Runtime |
| `GHelper-standalone.zip` | ~46 MB | 自带运行时，无需安装 |

直接运行 `GHelper.exe`，或用包内的 `GHelper (admin).lnk` 以管理员启动。

### 前置条件

| 条件 | 说明 |
|---|---|
| .NET 10 Desktop Runtime | portable 包需要，standalone 包自带 |
| PawnIO 2.2.0+ | 硬件控制必需（[下载地址](https://pawnio.eu)） |
| 关闭 Secure Boot | PawnIO 驱动加载必需 |
| 关闭 HVCI（内存完整性） | PawnIO 驱动加载必需 |
| 管理员权限 | SMU 访问必需 |

### 使用

1. 安装并启动 PawnIO
2. 以管理员权限运行 G-Helper
3. 电源页调节 PPT / APU slow
4. 高级设置页调节 CPU CO / iGPU CO / 温度墙

改 GPU CO 之前先看上面的「已知风险」。

---

## 文档

| 文档 | 说明 |
|---|---|
| [原项目 README](https://github.com/seerge/g-helper/blob/main/docs/README.md) | 完整功能说明（英文） |
| [中文 README](https://github.com/seerge/g-helper/blob/main/docs/README.zh-CN.md) | 完整功能说明（中文） |
| [原项目 Wiki](https://github.com/seerge/g-helper/wiki) | FAQ、故障排查、高级设置 |

---

## 免责声明

- 本项目为个人定制分支，非官方版本，与 ASUS、AMD 及原项目作者无关联
- 硬件调节涉及超频与降压，不当设置可能导致系统不稳定、数据丢失或硬件损坏
- 使用本软件造成的任何后果由使用者自行承担
- 请在修改任何硬件参数前备份重要数据

---

## 致谢

- [Serge](https://github.com/seerge) — G-Helper 原作者
- [ZenStates-Core](https://github.com/irusanov/ZenStates-Core) — SMU 命令参考
- [PawnIO](https://pawnio.eu) — 内核驱动框架
- [RyzenAdj](https://github.com/FlyGoat/RyzenAdj) — PM table 偏移参考
