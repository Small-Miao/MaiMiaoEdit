# 修复 Linux 双皮肤打包检查

v0.14.1 的桌面资源已移到 Skin/sd 和 Skin/dx。Linux 发布流程仍要求旧目录下的两张 PNG，导致两个架构都在启动检查步骤退出，Windows 产物也无法随 Release 一起发布。
