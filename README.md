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

### GPU 降压（Curve Optimizer）

原项目的 GPU CO 实现存在两个问题，本分支已修正：

| 问题 | 原实现 | 本分支 |
|---|---|---|
| 命令号 | PSMU `0xB7`（Strix Halo 返回 `0xFD` PREREQ） | PSMU `0x1F` |
| 参数编码 | `0x100000 - steps`（MP1 CPU CO 编码） | `((0x100000 if m<0 else 0) + m) & 0xFFFF` |
| 读回验证 | 无 | PSMU `0x20` |

**实测数据**（满频 2900 MHz）：

| GPU CO | VDDGFX | 温度 |
|---|---|---|
| -20 | 0.8741 V | 50.9°C |
| -24 | 0.8494 V | 46.0°C |
| **-26** | **0.8378 V** | **44.4°C** |

每步约降 **6.06 mV**，线性度良好。已验证安全下限为 **CO = -26**（-27 会因电压不足导致 GPU 运算出错）。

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
3. 进入 GPU 设置页，调整 Curve Optimizer 滑块

**注意事项**

- 降压只在 GPU **满频（约 2900 MHz）** 时生效，中频段效果不明显
- 修改 CO 时 GPU 应处于空闲状态，满载时切换可能导致黑屏
- 建议范围 **-26 ~ 0**，正值无实际效果
- 界面会显示实时频率，低于 2800 MHz 时降压未生效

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
