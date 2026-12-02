# scripts/package

## 用途

发布 win-x64 的可双击桌面目录：`ImageLyre.Welcome.exe` 与 `ImageLyre.App.exe` 同层。App 与 Welcome 现在互不引用，脚本分别发布后合并，不依赖 App 的 ProjectReference，也不依赖任何 `CopyWelcomeOutput` target。

## 用法

```powershell
pwsh scripts/package/publish-win-x64.ps1
# 默认输出：artifacts/publish/win-x64
```

可覆盖配置、RID 与输出目录：

```powershell
pwsh scripts/package/publish-win-x64.ps1 -Configuration Release -Runtime win-x64 -OutDir "$env:TEMP\lyre-publish-r2r"
```

发布根应包含：

```text
ImageLyre.App.exe
ImageLyre.Welcome.exe
ImageLyre.Welcome.dll / .deps.json / .runtimeconfig.json
ImageLyre.Module.*.dll / ImageLyre.Feature.*.dll
release.manifest.json
Avalonia / AtomUI / Cangming 运行依赖
```

## 为什么框架依赖 + R2R

R2R 把常用方法的预编译代码放进程序集，显著降低首帧与主窗体显示耗时；框架依赖让产物不复制整套 .NET 运行时，体积和发布复杂度都更小。发布测试中框架依赖 + R2R 是可用变体中首帧与主窗体都明显更快的组。这里不启用 self-contained、single-file 或 trimmed：实测它们分别受运行时/插件包版本冲突、`Assembly.Location` 为空和 IL 反射分析错误影响，当前不可用。

## 插件依赖补齐

`dotnet publish` 不复制插件工程的传递依赖（例如 `Cangming.PicoPlugins.Avalonias`）。脚本在 App/Welcome 合并后，从 `src/Plugins/**/bin/<Configuration>/` 复制插件 Release 输出文件到发布根；这一步只补运行依赖，不修改任何工程文件。

## 验证

脚本末尾执行 `ImageLyre.App.exe --plugins`，打印插件主 DLL 数和插件数。Release 下 Broken 不在输出时通常为 3；若为 4，检查是否混入了 Debug 故障样本。

## 边界变化时改哪份文档

先改启动/发布相关设计或计划，再改本脚本、本文件与对应冒烟脚本；不要把 App 的构建依赖重新加回 `ImageLyre.App.csproj`。
