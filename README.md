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

**5. CPU CO 与温度墙走 MP1，地址未经本机验证**

```
仓库 StrixHalo MP1:  0x03B10928 / 0x03B10978 / 0x03B10998
实测可用 MP1:        0x3B10530  / 0x3B10564  / 0x3B109C4
```

PSMU 地址两边一致（`0x3B10A20/80/A88`），GPU 降压不受影响。MP1 两组地址可能都有效，也可能只有一组对。用界面上的 SMU 探测面板验证。

### SMU 探测面板（临时）

高级设置页顶部有个临时调试面板，用于手动验证 SMU 命令：

| 控件 | 说明 |
|---|---|
| `cmd 0x` | 命令号，十六进制，不带 `0x` 前缀 |
| `arg 0x` | arg0，十六进制 |
| `MP1` 勾选 | 勾选用 MP1，不勾选用 PSMU |
| `Send` | 发送，结果显示在下方并写入日志 |
| `Read GPU CO` | 用 `0x20` 读回当前 GPU CO |

用法：填 `4C` + `0` + 勾 MP1 + Send，看返回 `OK` 还是 `FAILED`。可以据此判断哪组 MP1 地址有效。

确认后这个面板应当删除。

---

## 快速开始

### 下载

从 [Releases](https://github.com/NineBomb/G-Helper-AI_MAX_Plus_395/releases) 下载 `GHelper.exe`，直接运行即可。

### 前置条件

| 条件 | 说明 |
|---|---|
| .NET 8 Desktop Runtime | 运行必需 |
| PawnIO | 硬件控制必需（[下载地址](https://pawnio.eu)） |
| 关闭 Secure Boot | PawnIO 驱动加载必需 |
| 关闭 HVCI（内存完整性） | PawnIO 驱动加载必需 |

### GPU 降压使用

1. 安装并启动 PawnIO
2. 以管理员权限运行 G-Helper
3. 高级设置页 → iGPU 滑块

改之前先看上面的「已知风险」。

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
