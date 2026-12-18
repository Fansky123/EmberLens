# 焰镜账号服务

桌面端默认连接 https://tavern.fanapi.cc 。线上由同一个酒馆手记服务处理共用账号、钱包、充值、费率和订单。焰镜使用独立的 `/api/ember/analyze` 和 `/api/ember/coach`，酒馆原有 `/api/analyze` 和 `/api/coach` 保持兼容。此目录提供仅运行焰镜的自建服务，独立保管其本地数据。请勿让自建实例连接线上账本。用户可以跳过登录，直接在「设置 → 自备 API」连接自己的模型。自备密钥不会发给平台。普通下载包只有桌面程序、说明和授权文件。

## 从源码部署

在仓库根目录使用 Go 1.24 或更高版本构建。开发环境可执行以下命令。

```sh
go -C server run ./cmd/ember-admin -listen 127.0.0.1:17863 -origin http://127.0.0.1:17863/ember
```

访问 [开发环境后台](http://127.0.0.1:17863/ember/admin/)。默认使用操作系统配置目录下的 EmberLensOps，在 Windows 上位于 `%LOCALAPPDATA%\EmberLensOps`。用 `-data` 指定私有数据目录。首次启动生成的管理员凭据在该目录的 `admin-login.txt` 中。登录后更改密码，文件会随之移除。请保护整个目录，不要将数据库、凭证、日志或密钥提交到代码库。

部署时修改 `Ember/Membership.cs` 的 `Platform` 常量并重新编译客户端，如 `https://example.com/ember`。设置服务端 `-origin` 为完全相同的基地址。支持不带路径的独立域名，也支持由字母、数字、短横线和下划线组成的多段路径。除本机回环开发外使用 HTTPS。反向代理需要保留外部 Host 与完整路径，示例见 `deploy/ember.caddy` 和 `deploy/ember.service`。如果修改了路径，同步调整代理匹配规则。

- `/ember/health` 检测数据库可用性，`/ember/api/pricing` 公开模型状态和报价。
- `/ember/api/ember/analyze` 和 `/ember/api/ember/coach` 是该自建示例的焰镜提问接口。前一个 `/ember` 为示例挂载目录，线上共用后台的挂载位置是域名根目录。
- `/ember/admin/` 是管理界面。服务地址仅在源码中指定，客户端没有可编辑的账号服务地址。
- 默认数据文件为 `ember.db`。本机密钥文件为 `vault.key`。Windows 使用当前用户保护。生产环境可用 `-vault-file` 指向独立保管的 32 字节密钥，例如由 systemd 传入的凭据。备份时同时保护密钥和一致的 SQLite 快照，恢复时保持二者匹配。

## 运营配置

新账号初始余额为零。管理员可在模型设置选择 Responses 或 Chat Completions 协议，设置接口、密钥、模型和每百万 Token 单价。平台默认关闭模型调用，配置并启用后按实际用量结算。上游缺少完整用量时不会扣费。变更报价后客户端需重新确认。

收款默认关闭，本机 HTTP 运行不开放充值。公网 HTTPS 部署可在后台配置支付渠道。示例路径下通知地址为 `/ember/api/payment/epay/notify`，返回地址为 `/ember/payment/return`。只有验签并核对订单与金额后的有效通知才会入账。

## 测试

在仓库根目录运行 `go -C server test ./... -count=1`。将 EMBER_TEST_CLIENT 指向编译好的 Tests.exe，或直接使用 `node scripts/release.cjs`，可在隔离数据库上验证两档模型的客户端登录、选择、模拟计费、请求去重、订单幂等和注销。管理端和账号代码基于 MIT 许可的 Tavern，授权见 LICENSE.Tavern。
