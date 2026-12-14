# 第五阶段证据索引

- `baseline_stage4/`：第四阶段验收原图与 fast-test 副本（50 文件，约 36.5 MiB），只读历史基线。
- `pairs/contact_sheet_five_views.png`：五视角同机位 before/after 拼图。
- `pairs/contact_sheet_ui.png`：欢迎页 / HUD / 腕表 before/after 拼图。
- `pairs/handover_real_stage4_q10.png`：真实路线交班，明确标注不是模拟面板。
- `pairs/before/`、`pairs/after/`：同机位单图、`audio_events.json`、`performance.json`。
- `ui_fix/ui_fix_report.txt`：欢迎板固定、两入口和再次巡检的真实 UI 射线断言。
- `phase_final/`：最终七套 phase 的验收图。
- `stage4_quick_final/`：最新 stage4-quick 的 12 张图（含 A/B、腕表、真实交班、提前返航确认）。
- `audio_waveform_before_after.png`、`audio_metrics_before_after.json`：三句配音波形与响度。
- `earth_source_compare.png`：旧 2K 程序化地球与新真实 8K 源降 4K 的对照。
- `scene_dump.txt`：接手时场景层级/材质/灯光快照。
- `verify_stage5final7_summary.json`、`verify_stage5final_s4q_summary.json`：先前完整验收退出码。
- `verify_stage5fix2_s4q_summary.json`、`verify_stage5fix2_phase_summary.json`：本次收尾 stage4-quick/phase 的退出码。
- `ui_fix/ui_fix_report.txt`：最后一次目标 UI 测试的 14 条 PASS。

说明：`pairs/before` 是关闭第五阶段运行时表现层的同机位对照，不是未经任何资产准备的第四阶段原始存档；绝对基线请用 `baseline_stage4/`。模拟 3/3 交班图已删除，真实交班请用 `handover_real_stage4_q10.png`。详见主报告。
