# 修改焰镜的服务地址

普通玩家在「个人中心 → 设置自备 API」填写 Chat Completions 接口、模型名与密钥，即可直接调用自己的模型。密钥只在当前进程内使用。关闭主窗口时若选择收进托盘，程序仍在运行。右键托盘图标选择「退出焰镜」可结束本次会话。

## 改用自己的账号服务

1. 安装 Windows x64 的 .NET 10 SDK、Go 1.24 或更新版本、Node.js 和 Windows tar。
2. 在源码根目录运行 `go -C server run ./cmd/ember-admin`，在 [本机管理页](http://127.0.0.1:17863/admin/) 配置独立服务。首次登录与数据保管见 [后端说明](../server/README.md)。
3. 修改 [Membership.cs](../Ember/Membership.cs) 里的 `Platform`。开发环境可写 `http://127.0.0.1:17863`，生产环境填写你自己的 HTTPS 基地址。不要附加 `/api`。不要把商户密钥、管理员密码或公用模型密钥放进客户端。
4. 若需同时生成安装版，安装 NSIS 3 并将 `makensis.exe` 放入 PATH，或用环境变量 `MAKENSIS` 指定文件路径。执行 `node scripts/release.cjs`。如果 .NET 不在 PATH 中，可用 `node scripts/release.cjs "你的 dotnet.exe 路径"`。脚本构建客户端并运行测试，在 work 的独立目录下输出 EXE 安装包、ZIP 免安装包、校验文件和演示截图。
5. 不安装 NSIS 时可用 `node scripts/release.cjs --portable-only`。以后执行 `node scripts/installer.cjs work/实际构建目录` 可补打安装版。此命令先比对 ZIP、四个分发文件和原校验表，使用同一份程序打包，保留 ZIP 的原始校验值。

### 发布客户端更新

普通构建不需要签名密钥。自行分发客户端时，请同时修改 [DesktopUpdates.cs](../Ember/DesktopUpdates.cs) 中的 HTTPS 站点和 [UpdateRelease.cs](../Ember/UpdateRelease.cs) 中的公钥。仅修改会员服务地址仍会从原站检查更新。免安装版必须使用新的目录，安装版通过卸载程序和安装标记识别。

1. 在专用发布账户下执行 `dotnet run --project scripts/UpdateSigner -c Release -- init`，首次运行会在当前用户的 Windows CNG 密钥库生成不可导出的 ECDSA P-256 签名密钥，并打印可嵌入客户端的公钥。后续发布必须沿用原 Windows 用户和密钥。密钥丢失时，老客户端无法验证新密钥，需另行分发可信安装包。
2. 修改 `Ember/Ember.csproj` 的三段式版本号。用环境变量 `EMBER_UPDATE_NOTES` 提供 1 到 350 字的单行摘要，运行 `node scripts/release.cjs --sign-updates`。生成安装版和免安装版后，脚本核对版本及六个文件的 SHA-256，验证签名并用客户端实际执行两种更新包的校验流程。缺少原密钥或公钥不匹配会中止签名。
3. 将版本化的 EXE、ZIP 和校验文件发布到站点的 `downloads/` 下，确认外网可直接访问后，最后原子替换 `update-v1.json`。保留旧链接。更新请求不接受重定向，清单不能指定任意地址或启动参数。
4. 在已构建的测试程序目录执行 `Tests.exe --verify-update official`。它会读当前发布源、验证版本和签名，在临时目录下载两种包并校验文件，结束后清理临时文件，不启动安装程序。若要验收本地构建，将 `official` 换成构建目录。

### 验证 AI 提问

桌面测试会模拟从「投射物分裂」进入教练，检查百科优先级、升级记录、未同步的面板、直接发送和重复点击。自建版可独立运行。维护共用钱包的开发者可将 `EMBER_SHARED_SERVER` 设为酒馆工程的 `server` 目录，再运行发布脚本。它会用同一份客户端测试程序连接临时数据库和模拟模型，分别校验两档模型的焰镜摘要、请求编号和扣费。只在本机执行，不使用线上账号。

修改摘要顶层字段时，需要同步检查共享服务的 `emberTurn.prepare` 和 `Tests/CoachChecks.cs`。先让服务兼容新旧客户端，再发布新客户端。

### 验证安装包

在没有安装过焰镜且没有同名快捷方式的独立 Windows 测试账号下，安装 Python 3.10 或更新版本，执行 `python Tests/installer.py work/实际构建目录`。测试会真实安装到临时目录，写入当前用户的应用列表和快捷方式，检查重装、锁定文件保护、启动预览和卸载。测试会拒绝覆盖已有安装。安装程序使用 NSIS 静默参数 `/S`，可选 `/DESKTOP` 创建桌面快捷方式。如需指定安装路径，`/D=完整路径` 必须作为最后一个参数。
5. 解压 ZIP，使用新环境中的账号登录。切换后台后请重新登录。原有服务的账号、余额与登录凭证不会迁移到你的服务。

## 接口约定

客户端在 `Platform` 后加上以下路径。线上由一套账号服务维护钱包，两款助手独立登录。用户可以在一端退出而保留另一端会话。修改密码会撤销账号的登录状态。

| 用途 | 路径 |
| --- | --- |
| 账号 | `/api/register`、`/api/login`、`/api/me`、`/api/logout`、`/api/password` |
| 报价和选择模型 | `/api/pricing`、`/api/model` |
| 订单和流水 | `/api/orders`、`/api/ledger` |
| 焰镜按量提问 | `/api/ember/analyze` |
| 焰镜旧会员提问 | `/api/ember/coach` |

线上酒馆手记保留 `/api/analyze` 和 `/api/coach`。焰镜使用角色摘要，酒馆使用战棋局面。两边都由服务端选择提示词和核对报价。自备 API 的请求不会经过这些接口。随附的自建服务覆盖焰镜客户端需要的接口，独立使用自己的用户库和账本。

## 打包范围

`node scripts/source.cjs` 生成一份本地源码归档，包含桌面应用、测试、焰镜自建服务、部署示例、依赖说明和构建脚本。不会包含数据目录、数据库、用户截图、日志、开发缓存或安装包。第三方组件的来源与授权见 [NOTICE.txt](../NOTICE.txt) 和 [LICENSE.Tavern](../server/LICENSE.Tavern)。
