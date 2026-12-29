# 技术设计 · SakuraFrp 协作分享

[产品场景](why.md) · [任务清单](task.md)　本文为设计，未使用真实密钥或开通隧道。

## 现状与接入点

| main 现有位置 | 已有能力 | 设计变动 |
| --- | --- | --- |
| `MaiEditor.Game/SettingsDrawer.cs` | 设置抽屉 | 增加协作服务设置，按平台能力显示 |
| `MaiEditor.Game/RoomEntry.cs` | HostDialog、StartHost、JoinDialog | 选分享方式，房主本地入房成功后异步建隧道 |
| `MaiEditor.Game/RoomPanel.cs` | InviteDialog 手填 externalAddress | 手动地址与自动地址分开存放，按当前模式生成邀请 |
| `MaiEditor.Game/RoomSession.cs` | StopServices、离房清理 | 房间持有一个可取消、可释放的分享会话 |
| `MaiEditor.Collaboration/RoomHost.cs` | 回环监听、分配端口、Local、Invite | 保留监听地址和本地连接，单独传入外部地址 |
| `MaiEditor.Collaboration/Transport.cs`、`RoomClient.cs` | MAI1、域名与端口校验、WSS 同步和 HTTPS 素材 | 复用解析器与证书绑定，不改变协议 v3 |
| `MaiEditor.Collaboration/RoomHost.Network.cs` | 房主凭据、单次邀请、审批、重连 | 补回环转发回归测试及未认证连接限额 |

## 架构决策 ADR-01 · 隧道管理

| 选择 | 使用方式 | 实施与维护 | 主要限制 |
| --- | --- | --- | --- |
| **A · 开放 API 加官方 frpc（推荐）** | 编辑器建临时隧道、启动客户端、核验地址、回收资源 | 中等，维护 API 适配和进程管理。仅开房时多一个进程及少量请求 | 需保护账号密钥并处理异常退出 |
| B · 预建隧道加官方 frpc | 房主在控制台预建，编辑器选已有 ID 并启动 | 较低，运行开销与 A 接近 | 端口要匹配，容易与用户自己的启动器冲突，无法完成首次自动创建 |
| C · 外部启动器手动映射 | 用户自行启动，填写外部地址 | 最低，现有功能可直接保留 | 需手动维护地址和关停，不具备一键分享 |

采用 A，C 作为无需交给编辑器密钥的备用入口。B 不作为默认路径，不自动接管用户已有隧道。官方开放 API 管理服务端记录，SakuraFrp 版 frpc 拉取指定记录并建立转发。上游通用 frpc 的行为不能代替此验证。[开放 API 定义](https://github.com/natfrp/api/blob/master/openapi.yaml) · [frpc 手册](https://doc.natfrp.com/frpc/manual)

## 技术方案

```mermaid
sequenceDiagram
    participant H as 房主编辑器
    participant S as SakuraFrp API
    participant F as 本机 frpc
    participant N as TCP 节点
    participant G as 受邀成员
    H->>H: 回环开房并取得实际端口，房主先入房
    H->>S: 查询可用节点，创建临时 TCP 映射
    S-->>H: 隧道 ID
    H->>F: 仅启动这个 ID
    F->>N: 建立隧道
    H->>S: 按 ID 确认在线和公网端口
    H->>N: 经隧道核对房间 TLS 证书
    H-->>G: 房主自己分享一次性邀请
    G->>N: 建立 WSS 和 HTTPS 连接
    N->>F: 透明转发 TCP
    F->>H: 交给本机房间完成审批和同步
    H->>F: 停止本次进程
    H->>S: 核对后删除本次临时隧道
```

### API 与客户端

基址固定为 `https://api.natfrp.com/v4`。使用独立 HttpClient 和请求级 Bearer 认证，拒绝跨域重定向，密钥不进 URL。不要求输入网站密码、Cookie 或验证码。接口字段根据 [v4 定义](https://raw.githubusercontent.com/natfrp/api/master/openapi.yaml)、[用户信息](https://github.com/natfrp/api/blob/master/schemas/UserInfo.yaml) 和 [隧道结构](https://github.com/natfrp/api/blob/master/schemas/Tunnel.yaml) 设计。

| 步骤 | 接口或动作 | 约束 |
| --- | --- | --- |
| 绑定 | GET `/user/info` | 只投影账号摘要、可用额度等必要信息。失效时清掉会话授权 |
| 选节点 | GET `/nodes` 和 GET `/tunnels` | 用节点 ID 关联 host。核对账号等级、可创建标志、在线状态和剩余名额。默认排除强制另行认证、私有或无法判断适用性的节点。用户可指定节点，自动模式只在符合条件的节点中选，展示最终选择 |
| 建房 | RoomHost.StartAsync | 新建公网房间用回环和端口 0，读取实际 Port。已有房间沿用其回环监听。房主继续用 Local，公网地址不写入本地网卡 |
| 创建 | POST `/tunnels` | 发送随机短名、type=tcp、node、local_ip=127.0.0.1、local_port=实际端口。优先省略 remote 请求自动分配，联调核实规则。收到 201 立即记录 id，不能假定返回了完整外部地址 |
| 启动 | 官方 SakuraFrp frpc | 用独立进程环境 NATFRP_TOKEN 和 NATFRP_TARGET 传密钥与单个数字 ID。禁用 shell、写出配置和全局环境变量。使用隔离工作目录，限制输出长度并先脱敏，不保留原始日志 |
| 定址 | GET `/tunnels` | 按 id 查唯一记录，核对 node、type、local_ip、local_port、status、online。把节点 host 和 remote 的有效数字端口组成公网端点。优先域名，IP 按规范格式化，IPv6 加方括号。拒绝缺失、越界、非公网或含路径的地址 |
| 回收 | POST `/tunnel/delete` | ids 只传本次创建且归属已复核的一个 ID。核对 deleted 和 failed，超时先查状态，禁止批量猜删 |

客户端由房主从[官方下载页](https://www.natfrp.com/tunnel/download)获取，设置选择可信绝对路径。先核实操作系统、CPU 架构、来源和版本，再允许传密钥。首次方案不随安装包再分发二进制。支持路径变更后重新确认，拒绝从谱面目录、邀请或项目配置指定程序。运行权限保持为当前用户。

### 地址可用性与分享

1. 只有服务端报告目标隧道在线、对应 frpc 仍存活且端点合法时才进入验证。对该端点执行短时 TLS 握手，检查有效期和本房间 SHA-256 指纹，不申请成员席位，不产生票据。限制 DNS 解析至公网可路由地址，对实际连接地址复核，拒绝重定向。证书不符立即停用。
2. 本机回连超时显示「外部连接暂未验证」，提供重试、换节点或返回手动模式。自动模式未验证时不提供可用邀请。首轮联调覆盖不支持回连的网络，与真实异网设备交叉验证。
3. 把核验后的地址交给 RoomInvitation.CheckAddress 和 RoomHost.Invite(role, address)。完整邀请仍为 `MAI1|主机:公网端口|房间指纹|一次性票据`。保留旁观与编辑角色、10 分钟有效期、房主审批和原重连规则。加入方无需 frpc。TLS 在房间端终止，使用透明 TCP 同时承载 WSS 与 HTTPS。
4. 「复制邀请链接」拟用 `maieditor://join#<完整邀请的Base64URL编码>`。编码只用于传输。接收端限制协议、动作、长度和字段，拒绝多余参数，解码后走同一 Parse 和加入确认页。注册需由用户选择，处理冷启动、已有实例与未保存内容。系统可能记录链接或交给其他应用，只通过可信渠道分享。默认同时提供「复制完整邀请」兼容旧版，链接不经第三方短链。
5. 关分享时撤销本轮未使用邀请和待审批请求。现有 CancelInvites 会全局撤销，实施前给票据和申请增加仅服务端可见的分享批次，避免影响局域网邀请。房主身份仍需独立 hostKey，任何回环来源都不能单凭 IP 获得房主权限。

### 生命周期、数据与安全

- 控制器按房间实例隔离，状态为「未启用 → 准备 → 连接 → 验证 → 可分享 → 停止」。失败或取消统一清理。每次操作带代次标记，迟到回调不能覆盖下一间房。重复点击合并为一次创建。API、进程和探测都在后台运行，UI 只读取状态。
- 创建前持久化非敏感操作标识，成功后补记账号标识、隧道 ID、节点和端口。POST 结果不明时按随机标识复查，不能盲目重建。归属不唯一、配置被改或已由其他客户端接手时交给用户核对。凭据存系统凭据库或只留内存，退出时不把凭据写入待清理记录。
- 启动可先按 30 秒总预算、1 至 5 秒退避核对状态，联调后依服务限额调整。运行期以进程退出和连接事件为主，低频复核。限流遵循 Retry-After。断线先让原进程恢复，地址变化则失效旧邀请并明确提示成员需重新加入，禁止无提示迁移节点或自动付费。
- 主动停止先禁用复制并撤销相应邀请，随后停止自有进程，再核对删除临时记录。独立取消超时避免 UI 被清理卡住。退出时采用平台支持的父进程退出联动，避免端口被下一应用复用。异常退出后下次由同账号显式恢复清理，绝不按名称前缀批量删除。不终止其他 frpc。
- 保留房间人数、消息与素材大小限制，新增未认证连接总量和握手时限。转发来源可能共用回环地址，避免仅按来源 IP 限流。日志、遥测、崩溃报告、历史记录不得写入密钥、邀请票据、完整 URI 或原始 API 响应。只面向受邀成员，不提供公开列房、自动群发或公开招募。遵循[服务条款](https://www.natfrp.com/policy/tos)。

## 架构决策 ADR-02 · 平台分期

1. **Windows / Linux 桌面**。先做房主全流程及原客户端互通，分别核对 x64、ARM64 的官方客户端。没有可验证的匹配版本时保留手动映射。采用原生凭据库，Linux 无可用安全存储时仅在当前会话使用。
2. **Android 加入**。当前 Android 项目只链接部分离线素材文件，RoomEntry 与 RoomPanel 有条件编译限制，完整协作项目依赖 Microsoft.AspNetCore.App。先拆出不依赖桌面服务的客户端、传输协议及模型，复用 TLS 指纹验证。实现粘贴邀请、角色权限、媒体确认、断网恢复和切回本机项目。此阶段不要求手机配置账号。
3. **Android 开房**。先验证移动端房间监听、证书与 WSS/HTTPS 服务实现，再验证服务商允许的 Android 客户端集成和分发方式。若有官方可用组件，评估随 APK 封装和可见前台服务，验证后台、锁屏和网络切换。避免下载可执行文件后从可写目录直接运行。[Android 执行限制](https://developer.android.com/about/versions/10/behavior-changes-10) · [前台服务指南](https://developer.android.com/develop/background-work/services/fgs)。若仅能配合外部启动器，标注为手动模式，自动开房保持待验证。

## 测试与交付

先用模拟 API、假进程与本地 TCP 转发验证，不消耗真实额度。实施联调时用专用测试账号和无私有素材的测试谱，仅在明确开启的集成测试中创建资源，结束后核对账号隧道清单。逐期执行[验收清单](task.md)。出现问题可关闭服务入口，保留原有协作，不迁移谱面或升级协议。
