# 第三方组件与数据来源

## 拼音首字母表

[StockSpelling.cs](src/StockSpelling.cs) 中的汉字首字母表由 [make_initials.py](src/make_initials.py) 使用 [pypinyin 0.55.0](https://pypi.org/project/pypinyin/0.55.0/) 生成。生成后无需 Python 运行环境。下文保留随该版本提供的[原始许可声明](https://github.com/mozillazg/python-pinyin/blob/v0.55.0/LICENSE.txt)。

    The MIT License (MIT)

    Copyright (c) 2016 mozillazg, 闲耘 <hotoo.cn@gmail.com>

    Permission is hereby granted, free of charge, to any person obtaining a copy of
    this software and associated documentation files (the "Software"), to deal in
    the Software without restriction, including without limitation the rights to
    use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
    the Software, and to permit persons to whom the Software is furnished to do so,
    subject to the following conditions:

    The above copyright notice and this permission notice shall be included in all
    copies or substantial portions of the Software.

    THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
    IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS
    FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
    COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
    IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
    CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## 本机组件与构建工具

应用使用 Windows 自带的 WinForms、DPAPI、Win32 API 和 winsqlite3.dll。源码包不包含这些系统库及 .NET Framework。Windows 安装包可选用 [NSIS](https://nsis.sourceforge.io/License) 生成，源码包不含 NSIS 编译器。

## 行情、自选和名称

墨窗是独立项目，与东方财富、同花顺、腾讯或新浪无隶属关系。名称仅用于说明兼容性或数据来源。项目的 MIT 许可适用于原创代码和文档，不授予外部服务、行情数据、客户软件或商标的使用权。

公开仓库只含少量示例证券代码和名称，用于构建与测试。完整的离线名录、行情响应和用户自选库均未随源码分发。使用服务或另行分发数据及包含数据的二进制文件前，请核对相应来源的使用条件。网络请求范围见 [隐私说明](PRIVACY.md)。
