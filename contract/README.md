# 跨语言契约（C# ↔ Kotlin）

Windows 端（C#）先跑出「标准答案」，安卓端（Kotlin）用同一批数据断言。
两边任何一侧改了行为，测试就会红，避免三个月后两个启动器表现不一致。

## 文件说明

| 文件 | 内容 |
|---|---|
| `rules.json` | 规则求值：给定 os / arch / features，`allow/disallow` 的期望结果 |
| `maven.json` | Maven 坐标 → 本地相对路径 |
| `substitute.json` | 启动参数占位符替换（含未知占位符清空） |
| `merge.json` | `inheritsFrom` 合并结果：库顺序（同 GA 覆盖）、主类、参数数量 |
| `args.json` | 合成的现代 / 老版本 json 生成的完整启动参数 |

## 生成方式

```bash
dotnet run --project tools/YTLauncher.Contract -- contract
```

契约由 C# 实现生成，**C# 是当前的标准答案**。改动行为时：

1. 先改 C#
2. 重新生成契约
3. 检查 diff 是否符合预期（这是关键，不要无脑提交）
4. Kotlin 侧断言失败 → 按新契约改 Kotlin

## Kotlin 侧怎么用

```kotlin
val rules = Json.decodeFromString<List<RuleCase>>(File("contract/rules.json").readText())
for (case in rules) {
    assertEquals(case.expected, RuleEvaluator.isAllowed(case.rules, case.os, case.arch, case.features))
}
```

`args.json` 和 `merge.json` 建议做整体比对（列表相等），不要只比数量。

## 注意

- 契约里的合成版本 json 是**手写的**，不依赖网络，CI 里可以直接跑
- 端口、路径这类跟平台相关的值用 Windows 风格（`C:\...`），Kotlin 侧只比较字符串
- `features` 目前一个都不支持：带 `has_custom_resolution` 的规则会被判为不命中，
  这样 `--width ${resolution_width}` 不会被拼进参数
