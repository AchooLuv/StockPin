<h1 align="center">StockPin</h1>

<p align="center"><strong>A股 / 港股 / 美股 / 期货 / 场内基金，一屏盯盘。</strong></p>

<p align="center">轻量、半透明、始终置顶的 Windows 桌面行情小工具。</p>

<p align="center">
  <a href="https://github.com/AchooLuv/StockPin/releases/latest"><img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-5b6ea8?style=flat-square" alt="Platform"></a>
  <a href="https://dotnet.microsoft.com/"><img src="https://img.shields.io/badge/.NET-8.0-5b6ea8?style=flat-square" alt=".NET"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-5b6ea8?style=flat-square" alt="License"></a>
  <a href="https://github.com/AchooLuv/StockPin/releases/latest"><img src="https://img.shields.io/github/v/release/AchooLuv/StockPin?style=flat-square" alt="Release"></a>
</p>

## 界面

### 横向模式

**深海**

<p align="center"><img src="docs/horizontal-deepsea.png?v=1.15.4g" alt="横向模式 深海" width="100%"></p>

**暮紫**

<p align="center"><img src="docs/horizontal-muyu.png?v=1.15.4g" alt="横向模式 暮紫" width="100%"></p>

### 纵向小窗

| 深海 | 暮紫 |
| --- | --- |
| <img src="docs/panel-deepsea.png?v=1.15.4g" alt="纵向小窗 深海" width="330"> | <img src="docs/panel-muyu.png?v=1.15.4g" alt="纵向小窗 暮紫" width="330"> |

## 下载

到 [Releases](https://github.com/AchooLuv/StockPin/releases/latest) 下载：

| 版本 | 大小 | 说明 |
| --- | --- | --- |
| **完整版** `StockPin.exe` | ~63 MB | 内置 .NET 8 运行时，双击即用 |
| **精简版** `StockPin-lite.exe` | ~0.4 MB | 需已安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) |

- Windows 10 / 11 x64，免安装
- 配置保存在 `%APPDATA%\StockPin\config.json`
- 首次运行如有 SmartScreen 提示，点「更多信息 → 仍要运行」

## 功能

### 行情

- A股、港股、美股实时行情；A股按板块分组并显示大盘指数，港股显示恒生指数，美股显示纳指 / 道指
- 期货：布伦特原油、WTI 原油、上海原油，独立「期货」分组
- 场内基金：ETF / LOF，独立「基金」分组，3 位小数
- 期货、基金只做行情，不参与模拟持仓
- 美股盘前、休市 / 午休标注；悬停查看昨收、今开、最高 / 最低、月初 / 年初涨跌

### 小窗

- 纵向卡片 / 横向一行自由切换；横向只显示名称、价格、涨跌幅，按钮在最后
- 顶部操作栏自动隐藏，鼠标移入恢复
- 整块面板可拖动、自动贴边、别针固定
- 4 套主题；背景强度 0–100% 可调
- 原生 WPF，不内嵌浏览器；行情合并成一次请求，常驻占用低

### 持仓

- A股 / 港股 / 美股填好数量和成本价后计入模拟持仓，顶部显示市值和今日盈亏
- 港币、美元按实时汇率折算人民币
- 基金、期货不显示数量和成本价，行内标注「仅行情 · 不参与持仓」

### 更新

- 启动时检查 GitHub 最新 Release，每天最多一次
- 有新版本时在「设置 → 通用 → 关于」显示高亮的「新版本 vX」，点击下载并自动重启

## 使用

1. 双击运行，面板默认在屏幕右上角；按住任意文字拖动，松手自动贴边。
2. 顶部图标：固定 / 刷新 / 添加 / 设置 / 横向切换 / 隐藏；右键面板还有菜单。
3. **设置 → 自选股票**：输入代码、名称、基金代码或「期货」添加；A / 港 / 美 填好数量、成本价后计入持仓。
4. 点 **⇄** 切换横向小窗，横向条末尾 **⇅** 切回；点 **×** 收进托盘。

## 数据来源

<details>
<summary>展开查看数据来源</summary>

- A股 / 港股 / 美股 / 场内基金：腾讯行情 `qt.gtimg.cn`
- 美股盘前、汇率：新浪财经
- 股票 / 基金搜索、A股板块、板块涨跌、月初 / 年初基准：东方财富
- 期货：新浪 `hf_OIL` / `hf_CL` / `nf_SC0`

均免费、无需密钥，数据可能有延迟，仅供参考，不构成投资建议。

</details>

## 从源码构建

<details>
<summary>展开查看构建命令</summary>

需要 .NET 8 SDK：

```bash
# 完整版：单文件，内置 .NET 运行时
dotnet publish -c Release -r win-x64 --self-contained true -o dist

# 精简版：依赖已安装的 .NET 8 Desktop Runtime
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist-lite
```

产物：`dist/StockPin.exe`、`dist-lite/StockPin.exe`。

项目结构：`Views/` 面板与设置，`ViewModels/` 状态与轮询，`Services/` 行情 / 配置 / 更新，`Core/` 主题与模型。

</details>

## License

[MIT](LICENSE)
