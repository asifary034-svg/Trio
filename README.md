# Trio · Windows 版 Codex 账号管理器

Trio 是独立的 Windows 本地工具。每张卡片对应一个独立的官方 Codex CLI 登录目录，管理器没有账号数量上限。首次启动时默认提供 5 个账号位，可自行增减。已有配置会保留。手动选择账号后，Trio 会为该账号启动独立的 Codex CLI，不会自动换号或合并额度。官方对同一设备的付费账号另有限制，实际能登录几个以官方授权结果为准。只连接你本人拥有且获准在这台设备使用的账号。

## 快速开始

在 Windows 上下载仓库并解压，在包含 `Build.ps1` 的目录打开 PowerShell，运行以下命令编译并启动。

```powershell
.\Build.ps1
.\bin\Trio.exe
```

以下截图均使用模拟账号和用量数据。

![五个账号的独立额度、重置时间与预警](docs/accounts.png)

## 使用

1. 双击 Trio.exe。依赖 Windows 10/11 x64、.NET Framework 4.8 和支持 app-server 的官方 codex.exe。优先检测 Microsoft Store 的 OpenAI.Codex 注册包，其次检测 PATH 里的 codex.exe。
2. 每次在一张卡片上点「登录 ChatGPT」，在官方浏览器页面核对邮箱并完成授权。完成后再登录下一张。若两张卡片显示相同账号，检查浏览器里选择的身份。Trio 不需要用户提供令牌、密码或 Cookie。
3. 在「额度分配」中添加项目目录。每列合计不得超过 100%，每行对应一个本地目录。百分比为 0 表示不关联。例如某列填 60 和 30 对应预留 10%。各列完全独立。每列上方的预警线默认 10%，填 0 关闭该账号预警。保存后点卡片内的文件夹选定已分配的项目。
4. 点「按项目选账号」，选择左侧的项目，在右侧核对账号及剩余额度，再点「打开新会话」。同一项目的文件在磁盘上共享，账号登录和对话历史分别保存。请避免多个会话同时改写同一文件。每张卡片同时跟踪一个由 Trio 启动的终端。Trio 不切换 Codex 桌面版的账号，也不会把会话上下文移到别的账号。
5. 按 F5 或 Ctrl+R 刷新，或者手动开启每 2 分钟自动刷新。自动刷新仅本次运行有效。窗口较宽时，「刷新额度」左边的图标切换列表和卡片。官方用量页显示浏览器的当前账号，请核对邮箱。

![按项目选择账号打开独立 CLI 会话](docs/projects.png)

## 额度和本地估算

![为各账号独立设置项目预算与预警线](docs/allocation.png)

- 账号百分数来自 account/rateLimits/read，对应各自 Codex 周期的 100 减去已用百分数。只展示官方返回的周期。重置时间使用本机时区，到点后请刷新确认。官方未返回周期、拒绝访问或网络错误时不编造数字。
- 项目预算按每个周期的总量划分。本机在启动 CLI、刷新和终端退出时读取账号数据。对同一重置周期内增加的用量按百分点记账。例如项目分配 60%，运行期间账号剩余从 88% 降至 78%，项目约余 50 个百分点，且显示值不超过该账号的实际剩余量。
- 其他客户端的同时消耗也可能计入。若中途关闭 Trio、网络不可用、没有重置时间、跨周期或服务端延迟，部分用量可能无法归属。保持管理器运行到终端关闭，或定期刷新。关闭管理器不会关闭各终端。
- 预算和预警只在本机生效，不会实际预扣、转移或硬性限制订阅额度。达到预警线后会标色。开启自动刷新后会尝试发出 Windows 通知，受系统通知设置影响。不自动换号、不转发请求，不合并多个订阅。

## 本地数据

「···」可重命名、刷新、退出登录。退出登录会清空该卡片设置并保留旧会话文件。退出后可从同一菜单移除空卡片。资料存放于 %LOCALAPPDATA%\TrioForCodex。profiles.json 记录本地名称、项目目录、预算、用量估算和随机目录编号。每个账号的 CLI 独立保存配置、凭据和会话，使用 cli_auth_credentials_store="auto"。系统凭据库不可用时可能回退到本地 auth.json。不要上传或转发整个目录。

程序未做代码签名。可以检查源码后自行编译。使用官方 CLI 和系统浏览器，Trio 不另行搭建网络服务。

## 从源码构建

在解压后包含 Build.ps1 的目录中，用 PowerShell 执行下列命令。

    .\Build.ps1
    .\Build.ps1 -Test
    .\Build.ps1 -Test -Real

第一条仅编译，默认输出 bin\Trio.exe。第二条另跑本地模拟及 UI 测试。第三条再使用真实 CLI，在新建的空测试目录中检查账号状态、发起并立即取消授权，以及五个独立配置的并发读取。真实测试不打开浏览器，也不登录实际账号。独立构建不需要安装额外 NuGet 包。

## 官方资料

- [Codex App Server](https://developers.openai.com/codex/app-server/)
- [官方凭据存储](https://developers.openai.com/codex/auth/)
- [付费账号设备限制](https://help.openai.com/en/articles/20001559-understanding-card-and-device-limits-in-chatgpt)
- [Sign in with ChatGPT 条款第 3.1 节](https://openai.com/policies/sign-in-with-chatgpt-terms/)
- [Codex 定价和用量说明](https://developers.openai.com/codex/pricing/)
