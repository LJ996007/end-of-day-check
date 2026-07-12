# End-of-Day Check

一个轻量的 Windows 原生悬浮清单应用，面向“下班前固定检查项”场景。

## 功能

- WPF 原生悬浮窗，半透明、无边框、始终置顶、支持拖动记忆位置
- 托盘常驻，支持显示 / 隐藏、打开设置、退出
- 单实例运行，重复启动时唤起现有窗口
- 固定模板清单，支持新增、勾选、改名、删除
- 已完成事项折叠收纳，全部完成时提示“可以下班啦”
- 本地 JSON 持久化
- 按中国法定节假日 / 调休判断工作日，工作日 00:00 自动重置

## 数据文件

运行后会在 `%LocalAppData%\EndOfDayCheck` 下生成：

- `settings.json`
- `state.json`
- `holiday-calendar.json`

首次启动时会把程序内置的 `Data/holiday-calendar.json` 复制到本地数据目录。当前内置了 2026 年中国节假日与调休安排；后续年份缺失时会回退为“周一到周五”规则，并在设置页提醒。

## 开发命令

```powershell
dotnet build .\EndOfDayCheck.slnx
dotnet test .\EndOfDayCheck.slnx
```

## 发布

```powershell
.\publish.ps1
```

脚本会按 framework-dependent 方式发布到根目录下的 `publish` 文件夹，适合当前机器已安装 .NET Desktop Runtime 的场景。
