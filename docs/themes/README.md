# BMC Frost

[BMC-Frost.json](BMC-Frost.json) 是终端主题，包含前景、背景、光标、选区和 16 个 ANSI 颜色。[BMC-Frost-Highlights.json](../highlight-schemes/BMC-Frost-Highlights.json) 是可单独导入的输出高亮方案。两个文件可以一起用，也可以单独使用。

## 在 Elio 0.6.0 中导入

1. 下载所需的 JSON 文件。按 `Ctrl+Shift+P` 打开命令面板。
2. 选择 **导入颜色主题**，打开 `BMC-Frost.json`。主题名称为 **BMC Frost**。
3. 重新打开命令面板，选择 **导入高亮方案**，打开 `BMC-Frost-Highlights.json`。
4. 在 **设置 → 输出高亮** 里选择 **BMC-Frost-Highlights**，保存后生效。

高亮方案使用 10 个具名颜色和 14 条规则。修改文件顶部的颜色即可调整同类输出的颜色。编辑导入后的文件时，在设置中重新加载并保存。规则按顺序匹配，后面的规则覆盖前面的颜色。末尾四条规则依次为提示符、路径、主机和用户着色，请保持顺序。

这套规则沿用 Elio-Frost 的颜色，适配 Elio 自带的输出高亮。提示符和 IPv6 地址按常见文本格式匹配，遇到非标准提示符、邮件地址或复杂日志时，结果可能与 Elio-Frost 的内置识别不同。

## 示例

```text
root@lab:~/logs# journalctl -b
12:15:22 sensor[158]: CPU0_CATERR_N
12:15:23 service[159]: warning 192.0.2.10
12:15:24 service[159]: connected 2001:db8::1
12:15:25 watchdog[160]: 电源故障
```

## Import in Elio 0.6.0

Use **Import a color theme** in the command palette to open [BMC-Frost.json](BMC-Frost.json). For log highlighting, use **Import a highlight scheme** with [BMC-Frost-Highlights.json](../highlight-schemes/BMC-Frost-Highlights.json). Choose **BMC-Frost-Highlights** under **Settings → Output highlighting** and save.

Both files work independently. The scheme uses regular expressions for common shell prompts, log levels, hardware events, process names and IP addresses. Its prompt and IPv6 matches may differ from the original Elio-Frost matcher.
