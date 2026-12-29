# apkEditor

纯ai，零手搓。

Windows 桌面 APK 工具箱。打开 APK、用 smali 编辑 DEX、按「类 + 方法」写一键规则。签名和常用选项在「设置」里；清单、格式转换可用，插件界面已经留好，后续再接。

DEX 编辑走 Google smali/baksmali 3.0.9。

## 需要

从本仓库编译运行时：

- 64 位 Windows。发布脚本按 `win-x64` 打包。
- .NET 10 SDK。界面是 WPF，目标框架是 `net10.0-windows`，需要带 Desktop Runtime 的 SDK。
- JDK 17 或更高。引擎是 Java 进程，签名校验还要用 JDK 里的 `keytool`。`java.exe` 可从 PATH、`JAVA_HOME` 找到，也可在设置里指定。
- 第一次编译需要能访问网络：Gradle Wrapper 会从腾讯云镜像拉 Gradle 9.6.1，依赖走腾讯云 Maven 镜像，NuGet 包走默认源。仓库已带 Wrapper，不必另装 Gradle。

如果用 `release.ps1` 打出的自包含包，运行时不必再装 .NET 10，但仍需要 JDK 17+。

## 编译运行

本机编译：

```powershell
.\build.ps1
dotnet run --project src\ApkEditor.App\ApkEditor.App.csproj -c Release
```

第一次会通过 Gradle Wrapper 拉发行包和 smali 依赖，并打出 `engine/build/libs/apk-engine.jar`。Wrapper 使用腾讯云 Gradle 镜像，依赖走腾讯云 Maven 镜像。

也可以在 GitHub Actions 里编译，不必先在本机装 SDK：

1. 打开仓库 **Actions** → **Build** → **Run workflow**
2. 等这次运行变成绿色
3. 进入该次运行页面，在底部 **Artifacts** 下载 **apkEditor-win-x64**
4. 解压后运行 `apkEditor.exe`。这个包自带 .NET 运行时，本机仍需要 JDK 17+

## 布局

| 路径 | 作用 |
|---|---|
| `src/ApkEditor.App` | WPF 界面 |
| `src/ApkEditor.Core` | 引擎客户端、规则文件 |
| `engine` | Java DEX 引擎（打开 APK、反汇编/汇编、套规则、导出） |
| `rules/samples` | 示例规则 |

## 规则

JSON，匹配类和方法，动作包括 `return-true`、`return-void`、`replace-method-body`、`insert-prologue`。

仓库只附带示例规则，用来说明字段怎么写。具体改包规则请自行编写。用户规则保存在 `%AppData%\apkEditor\rules`。

## 格式转换

支持 APKS → XAPK、APKS → APK、XAPK → APK、APK → APKS。

**APK → XAPK** 尚未完成，界面上标了「待完成」，转换按钮不可用。

## 首次签名

第一次启动必须导入个人 Keystore（支持 `.jks`、`.keystore`、`.p12` 和 `.pkcs12`），并填写别名及密码。导入区提供“检测密钥可用性”，会实际读取私钥和证书链。导入后，APK 导出、规则修改后的导出和格式转换都会使用这份 Keystore。签名完成后会自动验签，证书缺失或验证失败时不会生成可交付的输出文件。

Keystore 密码用当前 Windows 用户的 DPAPI 加密后写入 `%AppData%\apkEditor\settings.json`。
