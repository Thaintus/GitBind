<div align="center">

<img src="aBase/doc/assets/GitBind.svg" width="84" height="84" alt="GitBind 图标" />

# GitBind

**让每个仓库，用对账号。**

专注本地多 Git 账号与仓库身份管理的桌面工具 · 基于 **.NET 10 + Avalonia** 构建 · 与系统 Git 无缝协作

[![Release](https://img.shields.io/github/v/release/Thaintus/GitBind?display_name=tag&label=Release&color=002FA7)](https://github.com/Thaintus/GitBind/releases)
[![Windows](https://img.shields.io/badge/Windows-x64-0078d4?logo=windows&logoColor=white)](#下载与安装)
[![macOS / Linux](https://img.shields.io/badge/macOS%20%2F%20Linux-Experimental-64748b)](#下载与安装)
[![.NET 10](https://img.shields.io/badge/.NET-10-512bd4?logo=dotnet&logoColor=white)](aBase/doc/DEVELOPMENT.md)
[![Avalonia](https://img.shields.io/badge/UI-Avalonia-0ea5e9)](aBase/doc/TECH_ARCHITECTURE.md)
[![Protocol](https://img.shields.io/badge/Protocol-SSH%20%2F%20HTTPS-22c55e)](#核心功能)
[![License: Apache-2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)

[下载安装](#下载与安装) · [核心功能](#核心功能) · [工作原理](#工作原理) · [快速上手](#快速上手) · [常用操作](#常用操作) · [数据与安全](#数据与凭据安全) · [使用指南](aBase/doc/USER_GUIDE.md) · [反馈问题](https://github.com/Thaintus/GitBind/issues)

</div>

---

## 简介

在同一台电脑上同时维护个人开源项目、公司内网仓库与多个托管平台时，最容易踩坑的就是**提交署名写错**或 **SSH / HTTPS 认证串号**。

**GitBind** 帮你把多套 Git 身份集中管理起来：为每个本地仓库清晰绑定对应账号，按需一键切换全局账号，同时保留原有 Git 配置快照便于随时无损还原。

> GitBind 只负责账号身份与仓库绑定，**不是 Git 图形客户端**。提交、推送、分支管理与冲突处理仍然继续在你习惯的终端或 IDE 中完成；程序通过系统 Git 工作，无需替换 Git。

---

## 核心功能

| 模块 | 能力说明 |
| :--- | :--- |
| **多账号管理** | 集中维护提交姓名、邮箱、HTTPS 凭据、SSH 私钥与所属平台，支持设置默认账号 |
| **项目身份绑定** | 为单个仓库绑定或切换账号，同时展示登记绑定与当前生效账号，支持一键离线同步外部修改 |
| **分组与高效整理** | 添加本地目录、按关键词即时搜索、自定义分组；支持长按拖动或右键调整账号、平台、项目与分组顺序 |
| **全局临时模式** | 一键切换全局统一账号并自动保存原配置快照，关闭后完整恢复原全局配置与各项目绑定 |
| **轻量仓库操作** | 按选定账号克隆仓库、测试远程连接、快进拉取，并支持按分组批量拉取 |
| **地址与平台管理** | 修改远程地址、一键互转常规 `SSH` / `HTTPS` 仓库地址，支持管理自建 Git 平台 |
| **日常实用体验** | 简体中文 / English 实时切换、系统托盘驻留、快速打开目录、项目搬移后无损重新定位 |

---

## 工作原理

```mermaid
flowchart LR
    User["开发者（终端 / IDE）"] -->|"日常 git commit / pull / push"| Git["系统 Git & OpenSSH"]
    App["GitBind Desktop (Avalonia)"] -->|"写入仓库/全局配置 & 保存快照"| Git
    App -->|"持久化账号/项目/分组"| DB[("本地 SQLite")]
    App -->|"加密存取 HTTPS 凭据"| Vault["系统机密存储 (DPAPI / Keychain / Secret Service)"]
    Git -->|"HTTPS 认证回调"| Helper["gitbind-credential 凭据助手"]
    Helper -->|"读取绑定关系"| DB
    Helper -->|"按需提取机密"| Vault
```

有效账号始终遵循单一决策优先级（详见 [账号生效规则](aBase/doc/USER_GUIDE.md#账号生效规则)）：

```text
全局模式账号  >  项目绑定账号  >  默认账号
```

---

## 下载与安装

前往 [Releases](https://github.com/Thaintus/GitBind/releases) 页面，按操作系统选择对应附件。**可下载版本与平台以发布页实际附件为准**；若无对应包体，可参考 [开发与构建指南](aBase/doc/DEVELOPMENT.md) 自行编译。

| 平台 | 支持级别 | 安装方式与说明 |
| :--- | :---: | :--- |
| **Windows x64** | 正式发行 | 下载 `GitBind-<版本号>-setup.exe`，按向导完成安装 |
| **macOS** | 实验包 | 支持 Apple Silicon / Intel；未完成签名、公证与实机验收，安装前请先阅读 [macOS 说明](aBase/doc/MACOS_PACKAGING.md) |
| **Linux** | 实验包 | 提供 x64 / ARM64 的 `.deb` 与便携 `.tar.gz`；依赖与密钥环要求见 [Linux 说明](aBase/doc/LINUX_PACKAGING.md) |

### Windows 安装前须知

- 需已安装系统 **Git**；使用 `SSH` 仓库时还需可用的 **OpenSSH**。
- 安装包已自包含 .NET 运行时，**无需**额外安装 .NET SDK 或 Runtime。
- 安装向导需要管理员权限。当前安装包未配置代码签名，请确认下载来源；发布页提供 SHA-256 时建议核对哈希。

<details>
<summary><b>展开查看：从旧版（含 GitBinder）升级注意事项</b></summary>

升级前请先从系统托盘菜单**完全退出**旧版应用，再运行新的 GitBind 安装包并**保留原安装目录**。旧版发布文件可能以 `GitBinder-` 开头；原址升级可保留已有 Git 配置所引用的凭据助手入口，旧版数据目录也会自动兼容延续。

</details>

---

## 快速上手

1. **检查环境**：打开「设置」确认 Git / SSH 路径，必要时点击「重新检测」。
2. **添加账号**：在「账号」页填写提交姓名、邮箱与所属平台，再按仓库协议录入 HTTPS 凭据或导入 SSH 私钥（邮箱可留空，详见 [提交姓名与邮箱](aBase/doc/USER_GUIDE.md#提交姓名与邮箱)）。
3. **添加项目**：在「项目」页添加已有本地目录，或点击「克隆仓库」下载到新目录。添加已有 Git 仓库时会尝试绑定已启用的默认账号；克隆时直接使用弹窗中选择的账号。
4. **绑定账号**：在项目卡片的「绑定账号」下拉框中切换账号，选定后立即生效；普通目录首次绑定时会先询问是否初始化 Git。
5. **测试连接**：配置好远程地址后点击账号旁的测试图标，通过后即可继续在终端或 IDE 中开发。

> [!IMPORTANT]
> **提交署名与远程权限是两回事。** 姓名和邮箱决定提交记录里的作者身份，`SSH` 私钥 / `HTTPS` 凭据决定远程认证权限；「测试」仅验证能否读取远程引用，不代表具备推送权限。

---

## 常用操作

### 同步在其他工具中改过的 Git 配置

点击**项目名后的刷新图标**即可离线读取该仓库当前的远程地址、`user.name` 与 `user.email`：若能唯一匹配已启用账号，直接更新软件内的绑定记录；无法匹配或存在歧义时弹窗提示并保留原记录。

> 刷新操作不联网、不写入 Git 配置，也不验证远程认证。应用启动与切换项目页时只读取软件已保存的数据，不会静默扫描仓库或覆盖你的外部修改。完整规则见 [刷新与外部修改](aBase/doc/USER_GUIDE.md#刷新与外部修改)。

### 快捷键、搜索与拖拽排序

- **快捷搜索与新建**：在账号、平台与项目页，按 `Ctrl+F`（macOS：`⌘F`）搜索，按 `Ctrl+N`（macOS：`⌘N`）分别新建账号、新增平台或添加本地目录；搜索框内按 `Esc` 清空关键词。
- **灵活排序**：右键点击账号、平台、项目或自建分组的**名称或空白处**，支持上移、下移、置顶或置底；也可**长按约 0.5 秒后拖动**实时调整顺序，松开保存、按 `Esc` 取消（筛选状态下仅调整可见项顺序）。

### 临时启用全局模式

在左侧栏下方选择目标账号并点击「开启全局模式」，GitBind 会先保存当前系统用户的全局 Git 快照，再写入全局配置并覆盖已绑定仓库的相关设置；关闭后自动恢复原配置。

- **退出应用不会自动关闭全局模式**。
- 未在 GitBind 登记的仓库仍遵循 Git 自身优先级（仓库已有本地配置可能覆盖全局配置）。

---

## 数据与凭据安全

GitBind 为纯本地工具，无需注册任何云端账号（仅在测试连接、克隆与拉取时访问网络）。

| 平台 | 默认数据目录 | HTTPS 机密存储机制 |
| :--- | :--- | :--- |
| **Windows** | `%LOCALAPPDATA%\GitBind\`（仅有旧库时自动延续 `%LOCALAPPDATA%\GitBinder\`） | 当前用户 Windows DPAPI |
| **macOS** | `~/Library/Application Support/GitBind/` | macOS 登录钥匙串（Keychain） |
| **Linux** | `$XDG_DATA_HOME/GitBind/` 或 `~/.local/share/GitBind/` | Secret Service / `libsecret` 密钥环 |

- 实际生效的数据目录可随时在「设置」中查看。
- **导入的 SSH 私钥会以文件副本形式保存在数据目录中**（macOS / Linux 权限为目录 `0700`、私钥 `0600`），请妥善保护本地数据目录。

> [!WARNING]
> 平台分类仅用于归类管理，**不限制凭据可用于哪些主机**。当前 HTTPS 凭据助手不会按账号所属平台的 Host 过滤返回凭据；在绑定账号、修改远程地址或开启全局模式前，请确认目标远程地址可信。

---

## 常见问题

<details>
<summary><b>添加或移除项目会改动我的本地代码吗？</b></summary>

不会。仅添加普通目录不会初始化 Git，只有首次绑定或保存远程地址时才会弹窗询问；移除项目会先解绑并恢复保存的 Git 配置快照，再删除软件内的登记记录，**绝不删除本地源码或仓库文件**；删除分组也不会删除项目。

</details>

<details>
<summary><b>IDE 里能拉取，为什么在 GitBind 里测试失败？</b></summary>

请核对仓库地址协议（`SSH` / `HTTPS`）与绑定账号已录入的凭据是否一致。GitBind 仅使用软件内录入账号的认证信息，不会借用 IDE 内部缓存的密码或会话。SSH 未知主机、带口令私钥等问题可查看 [连接问题排查](aBase/doc/USER_GUIDE.md#连接问题排查)。

</details>

<details>
<summary><b>关闭主窗口后为什么程序还在后台运行？</b></summary>

Windows / macOS 默认关闭主窗口时隐藏至系统托盘，可在托盘菜单选择退出，或在「设置」中关闭托盘驻留。Linux 默认关闭窗口直接退出，确认桌面环境支持托盘后可手动开启。

</details>

<details>
<summary><b>卸载或更换电脑时需要注意什么？</b></summary>

卸载前请先关闭全局模式并解绑相关项目，避免仓库的 Git 配置继续指向已移除的凭据助手。数据目录与系统机密存储强绑定当前机器/用户，不能直接拷贝作为跨设备迁移包，详见 [数据与迁移](aBase/doc/USER_GUIDE.md#数据与迁移)。

</details>

---

## 架构与源码构建

项目采用清晰的分层架构（`Desktop → Application → Domain`，`Infrastructure` 与 `Platform` 通过依赖注入提供实现），核心技术栈为 **.NET 10**、**Avalonia**、**CommunityToolkit.Mvvm** 与 **SQLite**，并独立输出遵循 Git Credential Helper 协议的 `gitbind-credential`。

```text
GitBind.slnx
├── src/
│   ├── GitBind.Desktop/           # Avalonia 界面、ViewModel、主题样式与本地化
│   ├── GitBind.Application/       # 业务用例编排与端口抽象
│   ├── GitBind.Domain/            # 领域实体、规则与有效账号决策器
│   ├── GitBind.Infrastructure/    # SQLite 仓储与系统 Git / OpenSSH 执行器
│   ├── GitBind.Platform/          # DPAPI / Keychain / Secret Service 与路径适配
│   └── GitBind.CredentialHelper/  # gitbind-credential 凭据助手可执行程序
├── tests/GitBind.Tests/           # xUnit 单元测试与隔离集成测试
└── build/                         # 构建、发布与多平台打包脚本
```

在安装 **.NET 10 SDK** 与系统 Git 的环境中可按需构建或打包（完整说明见 [开发与构建指南](aBase/doc/DEVELOPMENT.md)）：

```powershell
# 构建与单元测试
dotnet build GitBind.slnx -c Debug
dotnet test tests/GitBind.Tests/GitBind.Tests.csproj -c Debug --no-build

# 同时发布桌面端与凭据助手（Windows x64）
.\build\publish.ps1 -Runtime win-x64
```

---

## 文档与参与贡献

- **用户文档**：[完整使用指南](aBase/doc/USER_GUIDE.md)（账号规则、外部刷新、克隆与拉取、分组、数据迁移与故障排查）
- **开发文档**：[开发与构建](aBase/doc/DEVELOPMENT.md) · [技术架构](aBase/doc/TECH_ARCHITECTURE.md) · [设计资料索引](aBase/doc/设计文档索引.md) · [性能与资源使用](aBase/doc/PERFORMANCE.md) · [迭代记录](aBase/iteration/README.md)
- **打包文档**：[Windows 打包](aBase/doc/WINDOWS_PACKAGING.md) · [macOS 打包](aBase/doc/MACOS_PACKAGING.md) · [Linux 打包](aBase/doc/LINUX_PACKAGING.md)

欢迎通过 [Issues](https://github.com/Thaintus/GitBind/issues) 反馈问题或提交 Pull Request。提交 Issue 时请附带应用版本、操作系统、Git 版本、复现步骤及脱敏后的错误信息；涉及认证问题时请注明 `SSH` / `HTTPS` 协议与全局模式状态。**请勿上传密码、Token、私钥或真实用户数据库。**

---

## 许可证

本项目基于 [Apache License 2.0](LICENSE) 开源。
