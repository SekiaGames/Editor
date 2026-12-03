# Editor · 地图编辑器

地形笔刷、单位 / 可破坏物摆放、地图渲染。

工程内不含美术资源，`extract/` 由 `extract.command` 生成，运行时直接读工程内的 `extract/`。
表格相关的最小 ET 依赖直接编在工程里（`src/Shared/Tables/`，自持，不引用 Launcher），其余共享源码在 `src/Shared/` 与 `Generated/`。

## 资源

启动时 `ExternalAssets.Mount()` 按顺序：

1. `res://extract` 存在 → 直接用（开发态，资源由 `extract.command` 生成）
2. 否则读 `.godot/extract.pck`（打包缓存）或 exe 同级同名文件

保存 gmap 时嵌入 `.godot/extract.pck`（`extract.command` 用 `--export-pack "extract"` 生成）。
二进制表在 `assets/tables/`（`tables.bin` + 单表 `.w3tbl`），不进口 extract.pck，保存 gmap 时写成 `war3map.tables.bin`。
预设 `extract` 的平台填 `macOS`：`--export-pack` 会顺带跑一次 `dotnet publish`，平台决定 `-r` 目标；填 Windows 会去交叉编译 win-x64 的 AOT，本机没有运行时包，必然失败。
`.godot/exported/` 是导出缓存：资源内容没变就复用，依赖缺失时生成的残缺 `.res` 不会被重写，重新导出前必须清掉（脚本已内置）。
缓存缺失会直接报错，避免产出没有资源的 gmap。

| 场合 | 做法 |
|---|---|
| 直接跑 `godot --path Editor` | 先跑 `extract.command` 生成 `Editor/extract` |
| 保存 gmap | 需要 `Editor/.godot/extract.pck` |

## 命令

```bat
godot --path . --map="<地图>"
godot --path . --map="<地图>" --shot=out.png --no-brush --frames=120
godot --headless --path . -- "--map-report=<地图>"
godot --path . --map="<地图>" --unit-dump="<地图>" --doodad-dump="<地图>"
```

## 打包

macOS（产物在上一级目录，NativeAOT）：

```sh
godot --headless --path . --export-release "macOS" ../Editor.app
```

导出流程自己跑 `dotnet publish -c ExportRelease -r osx-arm64`，不用手动发布；要单独验证 AOT 编译：

```sh
dotnet publish WorldEdit.csproj -c ExportRelease -r osx-arm64
```

构建限制（两个工程一致）：禁止从 `.sln` 编译、禁用 `ExportDebug` 配置，只用 `Debug` / `ExportRelease`，且一律按 csproj 编译。

生成的 `Editor.app` 按可执行文件位置反推工作区（`.app` 的上一级），运行时从那里读 `extract.pck` 与 `test/map_gmap`，相对路径有效。命令行传入的相对路径同样以工作区为基准。

Windows：

```bat
extract.bat     资源 + extract.pck 缓存
export.bat      Editor.exe
```

## 目录

| 路径 | 内容 |
|---|---|
| `src/Core/Formats/W3x` | 地图解析（w3e / w3i / doo / wpm / w3u / w3d） |
| `src/Core/Formats/Slk` | 表格结构（读 `converted/Tables/*.json`） |
| `src/Core/Formats/Mpq` | 仅供 `War3Assets` 回退 |
| `src/Core/Map` | `MapDocument` |
| `src/Game/Assets` | 地形/悬崖/水面/单位/装饰物装配，资源定位 |
| `src/Game/Ui` | 视口、小地图、调色板、窗口 |
| `Demo/artlab` | 美术验证场景（生成物） |

## 注意

- `assets/shaders` 与 `Extract/assets/shaders` 是两份副本，改动需同步
- 解压逻辑不属于本工程
