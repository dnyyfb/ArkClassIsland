# ArkClassIsland 上架 ClassIsland 插件市场步骤

> 依据官方文档：https://docs.classisland.tech/dev/plugins/publishing.html （2026-11-28 核对）
> 上架硬性条件：开源项目 + 开源许可证（已备 GPL-3.0 LICENSE）+ 代码托管 GitHub。

## 已完成（本次准备）
- [x] 插件统一更名 ArkClassIsland（id `arkclassisland`、程序集 ArkClassIsland.dll、UI 显示名）
- [x] manifest.yml 补齐 name/description/author/version/apiVersion/supportedOSPlatforms
- [x] GPL-3.0 LICENSE、.gitignore
- [x] 官方一键打包 cipx + MD5 校验信息（cipx/ 目录，dist/ 留存副本）
- [x] 市场索引清单 store/arkclassisland.yml

## 执行状态（2026-11-29 更新）
- [x] 仓库已建：https://github.com/dnyyfb/ArkClassIsland （main 分支，19 文件，参考源码/二进制已排除）
- [x] 索引清单占位已替换为 dnyyfb 并推送
- [x] Release 已发：https://github.com/dnyyfb/ArkClassIsland/releases/tag/2.5.0.0 （cipx 966,588B + MD5 校验，匿名下载验证通过）
- [ ] **PR 暂缓（主人指示）**：fork 插件源仓库 → index/plugins-v2/arkclassisland.yml → PR，待主人确认后执行

## 原步骤存档（需要你的 GitHub 账号）
1. **建仓库**：在 GitHub 新建公开仓库 `ArkClassIsland`，上传项目源码（排除 bin/obj/dist/cipx/ClassIsland-master.zip，.gitignore 已配好）。
2. **替换占位**：把 `store/arkclassisland.yml` 里的 `<GITHUB_OWNER>` 全部替换为你的 GitHub 用户名/组织名（共 2 处：url、repoOwner）。
3. **发 Release**：Tag 严格填写 `2.5.0.0`（纯四段数字，不能带 v 等前缀），上传 `ArkClassIsland.cipx`，发行日志中粘贴 `checksums.md` 的内容（含 `<!-- CLASSISLAND_PKG_MD5 {...} -->`）。
4. **提交索引**：fork ClassIsland 插件源仓库（官方文档页「插件源仓库」链接进入），把替换好占位的 `arkclassisland.yml` 放到 `index/plugins-v2/` 下，发起 PR 等待审核。

## 后续版本发布
- 升 csproj 与两处 manifest 的 version → `dotnet publish -p:CreateCipx=true` → 新 Tag Release（同样带 MD5）→ 更新索引清单 version 后提 PR。

## 注意
- 本插件需配合幻菌科技方舟智慧服务服务端（ark.magicjun.cn）使用，其他用户安装后需有方舟账号与设备绑定才能用；description 已注明。
- 改 id（MJT.ClassIsland.Connector → arkclassisland）后，已安装旧插件的设备属于"新装插件"：旧配置目录 `data/Config/Plugins/MJT.ClassIsland.Connector` 需改名为 `arkclassisland` 才能保留设备 ID/令牌；组件与通知 GUID 未变，主界面布局不受影响。