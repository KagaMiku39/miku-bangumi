# 米库追番 0.3.9 开发版验收

DSH 会话 session-a60b3553-4a42-4c14-a6ac-acd773100085。主控 Codex 第 7 代，DSH 完成一轮只读验收建议和帮助草稿，任务 final-ui10。源码 C:\Users\KagaMiku39\Documents\ChatGPT\Project，work/dsh-0311，8e9a41f → 1f8e9a0，未推送。

## 已交付

- 开发版 C:\Users\KagaMiku39\Desktop\release\dev-yuc-direct\MikuBangumi.exe
- SHA256 B41A19C028CD7BE3EA0F1AC69EC88770CDFC8AA8A4E771974F175F1A63336AE2
- 仅替换了开发目录 exe 和使用说明.txt。原件 D:\Projects\Miku-Final-1219\backup-8e9a41f。原版 SHA256 1C9ED7300CEE55859FA1CF8AC56DF7028A012391624029E167CDD384C31305FE。
- 其余 24 个顶层文件逐一核对 SHA256 相同，5 部订阅、13 个任务、计划 Active=True 且 Queue=37，全局暂停 True。未启动用户目录程序，未恢复下载。没有打包 Wizard，未修改安装器，实验自动换源开关不变。
- 新番表、我的番剧、下载列表统一标题和操作布局。左键即时多选，Ctrl+A 限当前筛选，Esc 先清搜索再清选择。删除所选与清空列表分开显示，清空提示隐藏数量。确认默认取消，保留文件和回收站分开。回收要求完成、独占目录并通过原有文件检查。
- 直连移除同步清理对应计划项，并将高于基线的已删除集号写入 Dismissed，自动追新跳过，手动计划可补回。批量取消追番默认保留关联下载，失败时区分已退订与清理未完成。

## 验证与边界

D:\Projects\Miku-Final-1219 下 final.log 记录 WinForms Desktop 430 项，通过了计划调整和取消追番故障注入。Downloader 32、Recycling 34、Feed 48、YucCalendar 11、TorrentGuard 167，合计 722 项。发布版 layout.txt 168 DPI，未见 fit=False。final-*.png 为测试数据界面，速度和文件均非用户实况。
独立 qB 测试见 engine.log 与 engine\Program.cs，8 项通过。3 个本地构造的无对端种子，验证暂停恢复、回收跳过未完成共用目录、保留文件移除所选和全部、队列与跳过集合状态。已关闭独立 qB。没有真实视频吞吐测试或实际回收视频，未验收真实开机流程。下轮若测真实下载或制作安装包先向用户确认。