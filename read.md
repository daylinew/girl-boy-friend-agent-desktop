# 动作图片生成与上传说明

项目完整说明请阅读 [README.md](README.md)。

角色包通过统一提示词生成八张透明背景 PNG，再连同 `manifest.json` 上传到 `community-packs/<pack-id>/`。提示词、动作变量、负面提示词和命名规则见 [docs/ASSET_PROMPT.md](docs/ASSET_PROMPT.md)。

提交前必须确认：

- 八张图保持同一角色、服装、画风和比例。
- PNG 为透明背景，不带文字、水印、Logo 或棋盘格底纹。
- 图片及生成素材允许在所声明的许可证下公开再分发。
- 没有上传本地 API 密钥、私人配置、`agent-settings.dat` 或不准备公开的 PNG。

提交前运行：

```powershell
powershell -File .\scripts\audit-repository.ps1
```
