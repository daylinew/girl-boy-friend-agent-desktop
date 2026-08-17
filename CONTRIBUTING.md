# Contributing

欢迎提交代码、文档、角色包和新的 Agent 工具。

## 角色包 Pull Request

- 目录必须是 `community-packs/<pack-id>/`。
- 必须包含通过 schema 校验的 `manifest.json` 和八个动作 PNG。
- 推荐尺寸为 1024×1536，透明背景，单张建议不超过 4 MB。
- PR 描述需注明作者、许可证、生成工具、提示词，以及是否使用参考图。
- 只能提交你有权按所声明许可证再分发的素材。
- 角色必须是明确的成年人；不接受色情、剥削、仇恨或未经授权的真人肖像。

## 代码贡献

1. 从 `main` 创建分支。
2. 运行 `powershell -File .\build.ps1`。
3. 运行 `powershell -File .\scripts\audit-repository.ps1`。
4. 提交说明清晰的 Pull Request。

## 凭据规则

不要提交真实 API 密钥、访问令牌、Cookie、个人 `.env`、加密设置文件或包含凭据的日志。扫描通过不代表密钥一定安全；提交前仍需人工检查暂存区。
