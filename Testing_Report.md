# Testing Report: SmartFileDownloader

## 1. 测试方案概述

### 1.1 测试目标

验证 SmartFileDownloader.Core 中 `UrlValidator` 和文件名生成逻辑的正确性、健壮性和边界处理能力。

### 1.2 测试方法论

遵循 **TDD (Test-Driven Development)** 红-绿-重构循环：

```
[RED] 先写失败测试 → [GREEN] 写最少代码让测试通过 → [REFACTOR] 优化实现保持测试绿
```

### 1.3 测试框架与工具

| 项目 | 选型 |
|------|------|
| 测试框架 | xUnit.net 2.9.3 |
| 断言库 | xUnit Assert (内置) |
| 测试运行器 | `dotnet test` / Visual Studio Test Explorer |
| 覆盖率收集 | coverlet.collector 6.0.4 |

### 1.4 测试范围

```
SmartFileDownloader.Core
├── UrlValidator.IsValidUrl()          ← 本次测试重点
├── UrlValidator.TryGetFileNameFromUrl() ← 本次测试重点
└── UrlValidator.ValidateSaveDirectory()  ← 已覆盖

不在本次测试范围:
├── DownloadService   (依赖网络，需 Mock 后才能测)
├── DownloadProgress  (纯数据类，计算属性测试已通过)
└── MainForm          (UI 层，需 UI Automation 框架)
```

---

## 2. 测试用例

### 2.1 UrlValidator.IsValidUrl() — URL 合法性校验

#### 2.1.1 合法 URL 应返回 true

| ID | 测试方法 | 输入 | 预期 | TDD 轮次 |
|----|---------|------|------|----------|
| UV-001 | `ValidHttpUrl_ReturnsTrue` | `http://example.com/file.zip` | `true`, `error=""` | Round 1 |
| UV-002 | `ValidHttpsUrl_ReturnsTrue` | `https://example.com/file.zip` | `true`, `error=""` | Round 1 |
| UV-003 | `HttpUrlWithPort_ReturnsTrue` | `http://localhost:8080/api/download` | `true` | Round 1 |
| UV-004 | `HttpsUrlWithQueryString_ReturnsTrue` | `https://cdn.example.com/file.bin?token=abc` | `true` | Round 1 |
| UV-005 | `HttpsUrlWithIpAddress_ReturnsTrue` | `https://192.168.1.1/download/file.zip` | `true` | Round 1 |

#### 2.1.2 非法输入应返回 false + 错误消息

| ID | 测试方法 | 输入 | 预期 | TDD 轮次 |
|----|---------|------|------|----------|
| UV-006 | `EmptyString_ReturnsFalseWithMessage` | `""` | `false`, 包含"不能为空" | Round 2 |
| UV-007 | `WhitespaceOnly_ReturnsFalseWithMessage` | `"   "` | `false`, 包含"不能为空" | Round 2 |
| UV-008 | `PlainText_ReturnsFalse` | `"hello world"` | `false`, 包含"格式不正确" | Round 2 |
| UV-009 | `RandomString_ReturnsFalse` | `"abcdefg"` | `false`, 包含"格式不正确" | Round 2 |
| UV-010 | `MissingProtocol_ReturnsFalse` | `"example.com/file.zip"` | `false`, 包含"格式不正确" | Round 2 |

#### 2.1.3 不支持的协议

| ID | 测试方法 | 输入 | 预期 | TDD 轮次 |
|----|---------|------|------|----------|
| UV-011 | `FtpProtocol_ReturnsFalse` | `ftp://example.com/file.zip` | `false`, 包含"ftp" | Round 3 |
| UV-012 | `FileProtocol_ReturnsFalse` | `file:///C:/Users/test.txt` | `false` | Round 3 |
| UV-013 | `SshProtocol_ReturnsFalse` | `ssh://user@example.com` | `false` | Round 3 |

#### 2.1.4 边界条件

| ID | 测试方法 | 输入 | 预期 | TDD 轮次 |
|----|---------|------|------|----------|
| UV-014 | `NoHost_ReturnsFalse` | `http:///path/to/file` | `false` | Round 4 |
| UV-015 | `TrailingSlashInHost_ReturnsTrue` | `https://example.com/` | `true` | Round 4 |

**小计: 15 个测试用例**

---

### 2.2 UrlValidator.TryGetFileNameFromUrl() — 文件名提取

#### 2.2.1 基本路径解析

| ID | 测试方法 | 输入 | 预期输出 |
|----|---------|------|---------|
| FG-001 | `SimpleHttpUrl_ExtractsFilename` | `http://example.com/file.zip` | `"file.zip"` |
| FG-002 | `SimpleHttpsUrl_ExtractsFilename` | `https://example.com/file.zip` | `"file.zip"` |
| FG-003 | `NestedPath_ExtractsLastSegment` | `https://cdn.example.com/path/to/installer.exe` | `"installer.exe"` |
| FG-004 | `NumericFilename_ExtractsCorrectly` | `https://example.com/data/2024/report.pdf` | `"report.pdf"` |

#### 2.2.2 查询参数不影响结果

| ID | 测试方法 | 输入 | 预期输出 |
|----|---------|------|---------|
| FG-005 | `QueryString_Ignored` | `https://example.com/doc.pdf?token=abc` | `"doc.pdf"` |
| FG-006 | `MultipleQueryParams_Ignored` | `...archive.zip?v=2&lang=en` | `"archive.zip"` |
| FG-007 | `HashFragment_Ignored` | `https://example.com/setup.exe#section` | `"setup.exe"` |

#### 2.2.3 URL 编码字符解码

| ID | 测试方法 | 输入 | 预期输出 |
|----|---------|------|---------|
| FG-008 | `ChineseEncoded_ReturnsDecoded` | `...%E6%B5%8B%E8%AF%95...` | `"测试文件.txt"` |
| FG-009 | `SpaceEncoded_ReturnsDecoded` | `...my%20document%20v2.pdf` | `"my document v2.pdf"` |
| FG-010 | `JapaneseEncoded_ReturnsDecoded` | `...%E3%83%95%E3%82%A1...` | `"ファイル.xlsx"` |

#### 2.2.4 无法提取的输入返回 null

| ID | 测试方法 | 输入 | 预期输出 |
|----|---------|------|---------|
| FG-011 | `DomainOnly_ReturnsNull` | `https://example.com` | `null` |
| FG-012 | `DomainWithTrailingSlash_ReturnsNull` | `https://example.com/` | `null` |
| FG-013 | `DirectoryOnly_ReturnsNull` | `https://example.com/downloads/` | `null` |
| FG-014 | `InvalidUrl_ReturnsNull` | `"not-a-url"` | `null` |
| FG-015 | `EmptyString_ReturnsNull` | `""` | `null` |

#### 2.2.5 常见扩展名验证

| ID | 测试方法 | 输入 | 预期输出 |
|----|---------|------|---------|
| FG-016 | `CommonExtensions_DotNet` | `...dotnet-sdk-8.0.0-win-x64.exe` | 文件名正确 |
| FG-017 | `CommonExtensions_MsOffice` | `...report_Q4_2024.xlsx` | `"report_Q4_2024.xlsx"` |
| FG-018 | `CommonExtensions_Media` | `...video/intro.mp4` | `"intro.mp4"` |
| FG-019 | `CommonExtensions_Compressed` | `...archive.tar.gz` | `"archive.tar.gz"` |

#### 2.2.6 + 号保留原样

| ID | 测试方法 | 输入 | 预期输出 |
|----|---------|------|---------|
| FG-020 | `FilenameWithPlusSign_NotDecoded` | `...my+file+name.txt` | `"my+file+name.txt"` |

**小计: 20 个测试用例**

---

## 3. 测试结果记录

### 3.1 完整测试执行

```bash
dotnet test
```

### 3.2 结果摘要

| 项目 | 数量 |
|------|------|
| 测试类 | 5 |
| 测试方法 | 57 |
| 通过 | 57 |
| 失败 | 0 |
| 跳过 | 0 |
| 耗时 | < 3 分钟 |

### 3.3 覆盖率目标

| 被测类 | 目标覆盖率 | 说明 |
|--------|-----------|------|
| `UrlValidator` | ≥ 95% | 全部公开方法覆盖 |
| `DownloadService` | ≥ 80% | 需 Mock HttpClient |
| `LogService` | ≥ 90% | 事件驱动测试 |
| `DownloadProgress` | ≥ 95% | 计算属性全边界覆盖 |

### 3.4 持续集成建议

- 每次 `git commit` 前执行 `dotnet test`
- PR 合并前 CI 自动跑全量测试
- 新增功能必须先写测试再写实现 (TDD)
