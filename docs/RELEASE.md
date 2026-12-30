# 发布流程

## 准备

1. 更新版本记录，核对 `src/InkBar.cs` 的程序集版本、程序内显示和请求版本、构建和发布脚本、安装脚本、快速指南及 README。当前文件名中的 `410` 对应版本 `4.10`。
2. 检查 `.gitignore` 中的公开清单。每个允许发布的文件都有一条 `!/相对路径`。目录例外以斜线结尾。导出脚本只读取明确列出的文件，拒绝路径穿越、链接和部分敏感文件类型。
3. 在 Windows 上运行 `.\src\Build.ps1 -Target Test -ExampleCatalog`。按需另做联网验证。检查截图只包含演示数据，核对依赖许可。
4. 首次公开仓库时配置私密漏洞报告渠道。检查仓库默认分支和 GitHub Actions 设置。不要上传本机开发目录的历史、配置、缓存或凭据。

## 生成附件

仅导出源码可运行 `.\scripts\Export-Source.ps1`，生成 `outputs/mochuan-4.10-open-source.zip`。导出读取工作树，包括清单里尚未提交的修改。发布正式版本时从干净的提交构建。

```powershell
.\scripts\New-Release.ps1
```

脚本在 `artifacts` 下新建独立目录，从源码压缩包重新解压构建，使用示例名录。它会在 `outputs/public` 写入源码包、便携包和 `SHA256SUMS.txt`。不会启动程序、修改桌面或上传附件。

如需中文安装包，使用 NSIS 3.11 的 `makensis.exe`。可以将编译器加入 PATH，或显式指定路径。

```powershell
.\scripts\New-Release.ps1 -Installer -Compiler 'C:\Program Files (x86)\NSIS\makensis.exe'
Get-Content .\outputs\public\SHA256SUMS.txt
Get-FileHash .\outputs\public\*.zip -Algorithm SHA256
```

## 发布前检查

- 解压源码包，确认隐藏的 `.github`、`.gitignore`、许可和声明都在。用解压后的代码独立构建和测试。
- 便携包和安装目录都应带上 `LICENSE`、`THIRD_PARTY_NOTICES.md`。避免只发布脱离许可声明的可执行文件。
- 使用独立 Windows 测试用户验证安装、启动与卸载。卸载应保留用户自选和设置。
- 仅上传本次校验清单列出的附件和该清单。校验值用于比对文件内容，当前二进制没有数字签名。
- 首次导入建议只解压源码包，在解压后的项目目录新建仓库。已有仓库可在专用分支提交。检查暂存文件后再自行决定公开范围、远程地址和发布时间。
