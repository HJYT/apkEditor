# apkEditor

Windows 桌面 APK 工具箱。打开 APK、用 smali 编辑 DEX、按「类 + 方法」写规则，以及清单编辑、APKS/XAPK 格式转换。签名和常用选项在「设置」里。

DEX 编辑走 Google smali/baksmali 3.0.9。

## 需要

- Windows 10 1607+
- .NET 10 SDK
- JDK 17+（PATH 或 `JAVA_HOME`）

## 编译运行

```powershell
.\build.ps1
dotnet run --project src\ApkEditor.App\ApkEditor.App.csproj -c Release
```

第一次会通过 Gradle Wrapper 拉依赖并打出 `engine/build/libs/apk-engine.jar`。

## 布局

| 路径 | 作用 |
|---|---|
| `src/ApkEditor.App` | WPF 界面 |
| `src/ApkEditor.Core` | 引擎客户端 |
| `engine` | Java DEX 引擎 |

规则由用户在界面里创建，保存在 `%AppData%\apkEditor\rules`。
