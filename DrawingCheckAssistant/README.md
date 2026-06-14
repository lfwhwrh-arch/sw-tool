# 图纸发布检查助手

这是一个 C# SolidWorks Add-in 插件骨架，第一版目标是把发布前的高频图纸问题做成自动检查。

## 当前检查项

| 编号 | 检查项 | 当前实现 |
| --- | --- | --- |
| DCA001 | 图号/名称/型号是否与文件名一致 | 按 `fileNamePattern` 精确比对；属性不足时退回包含性比对并提示 |
| DCA002 | 材质是否正确 | 检查材质是否为空，是否在规则表标准材质/别名中 |
| DCA003 | 重量是否正确 | 读取标题栏重量，与模型质量属性按容差比对 |
| DCA004 | 轴测图是否渲染 | 检查是否存在轴测图及着色模式；无法读取时明确提示 |
| DCA005 | 技术要求是否齐全 | 按规则表关键词检查技术要求文本 |
| DCA006 | 技术要求中表面处理是否与材质对应合理 | 通过材质-表面处理规则表判断 |
| DCA007 | 外形尺寸如长宽高或者最大直径 | 先按尺寸文本关键词检查，后续增强为几何尺寸覆盖判断 |
| DCA008 | 零件特征孔到边距离 | 先识别模型孔特征，再检查孔边距标注证据 |
| DCA009 | 零件特征尺寸 | 按模型中的孔/槽/倒角/圆角/螺纹特征逐项检查标注证据 |
| DCA010 | 悬空标注 | 检查失去引用的尺寸或注释 |

## 规则表

插件启动时会在输出目录查找：

```text
drawing-check-rules.json
```

如果不存在，会复制一份样例配置。样例文件在：

```text
Rules\drawing-check-rules.sample.json
```

规则表示例：

```json
{
  "material": "Q235",
  "aliases": [ "Q235A", "Q235B", "碳钢" ],
  "allowedSurfaceTreatments": [ "喷粉", "喷漆", "镀锌", "发黑" ]
}
```

后续维护标准时，优先改 JSON，不需要改插件代码。

## 构建要求

- Windows
- .NET Framework 4.7.2 Developer Pack
- Visual Studio / MSBuild
- SolidWorks 客户端

项目当前采用晚绑定方式调用 SolidWorks COM API，不需要在编译时引用 `SolidWorks.Interop.*` 程序集。这样方便先生成 DLL，后续在 SolidWorks 中按真实图纸逐项校准 API 调用。

## 注册方式

你的 SolidWorks 2022 插件列表读取的是 `HKLM\SOFTWARE\SolidWorks\AddIns`，推荐用管理员权限注册：

```powershell
powershell -ExecutionPolicy Bypass -File .\Register-Machine.ps1
```

如果某些机器支持当前用户插件注册，也可以使用：

```powershell
powershell -ExecutionPolicy Bypass -File .\Register-CurrentUser.ps1
```

如果要用传统 COM 注册方式，需要管理员权限：

```powershell
RegAsm.exe DrawingCheckAssistant.dll /codebase
```

打开 SolidWorks 后，在插件列表中启用“图纸发布检查助手”，工具栏会出现“图纸检查”按钮。

## 推荐下一步

1. 根据公司标题栏字段，调整规则表里的属性名：名称、型号、材质、重量、表面处理。
2. 在 5-10 张真实图纸上试跑，记录误报和漏报。
3. 继续把 `DCA008` 升级为孔中心到外轮廓的几何距离计算。
4. 增加“检查通过并发布”按钮，自动导出 PDF/DXF/STEP。
