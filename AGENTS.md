# MaiEditor 仓库协作约定

- 使用简体中文说明变更。文本文件保存为 UTF-8，遵循 .editorconfig 和 .gitattributes。
- 每次完成项目更新，同步相关文档与 helloagents 知识库，运行受影响的构建和测试。检查 git status 和待提交差异，只暂存本次修改。
- 除非用户当次另有要求，每次更新完成后创建描述实际变化的 Git 提交，推送当前分支到 origin，再核对远端提交号。默认分支为 main，origin 为 https://github.com/Small-Miao/MaiMiaoEdit.git。
- 如推送因权限、网络或远端分歧失败，保留本地提交，说明阻碍及未推送的提交号。禁止强制推送、擅自改写历史或覆盖用户的未提交改动。
- 正式发版时同步 Directory.Build.props、helloagents/CHANGELOG.md 与 README 版本展示，使用 v主版本.次版本.修订号 的附注标签。日常更新只提交并推送分支。
- 不提交本地曲包、上游检出、构建输出、密钥或签名证书。修改第三方代码或素材时核对来源及许可。
