"""Offline player/engineering still index for Phase 2B OrbitPilot runs."""
import argparse
import json
from pathlib import Path

# Each pair: (label, left_file, right_file, note, folder_key)
# folder_key: "standard" (shift 3), "polar" (shift 2), "b1hot", "b3n2", "b4early"
SHOTS = [
    ("舱内供电", [
        ("欠压", "Power", "ext-power-dark", "P-01 显示 18.6 V。先看主舱顶灯和后方舱环在欠压时的亮度。", "standard"),
        ("行程过半", "Power-drag", "ext-contacts-half", "手柄在中段时电路仍断开。观察第四块翘板和转轴。", "standard"),
        ("松手回弹", "Power-ready", "ext-contacts-released", "右侧记录松手后的复位，左侧供对照。中途松手不会提交维修。", "standard"),
        ("主舱", "Power-online", "ext-power-core", "合闸后主舱近端灯带首先上电，符合 1216 白色恢复光照。", "standard"),
        ("穹顶", "Power-online", "ext-power-dome", "供电波前越过主舱，穹顶支路接通。后舱保持应急照明。", "standard"),
        ("后舱", "Power-online", "ext-power-aft", "后舱支路开始恢复，沿用走廊工程机位。", "standard"),
        ("额定照明", "Power-online", "ext-power-lit", "主舱、穹顶和后舱均已送电，风机达到额定转速。", "standard"),
    ]),
    ("近地轨道", [
        ("月面", "lunar", "ext-moon", "穹顶注视月球打开 20 倍观测窗，右侧工程机位检查环形山与明暗交界。", "standard"),
        ("太阳", "sun-sighting", "ext-sun", "太阳、舱外主光和太阳翼使用同一方向。", "standard"),
        ("大气边缘", "vista", "ext-limb", "穹顶窗外的日照弧线与贴近地球边缘的气辉。", "standard"),
        ("极区", "orbital-dusk", "ext-polar", "第二班高纬航段，地平线附近呈微弱绿色极光帷幕。", "polar"),
        ("夜侧", "orbital-dusk", "ext-night", "从明暗交界转向夜侧，云层下城市灯点随遮挡减弱。", "standard"),
        ("伴飞星", "vista", "ext-escort", "伴飞星双翼与航行灯长焦对照。", "standard"),
    ]),
    ("机械臂", [
        ("停靠", "arm", "ext-arm", "抬头对齐脚限位器，检查斜撑与腕环接缝。", "standard"),
        ("左腕", "arm", "ext-dock-wrist0", "停靠时左侧腕环与手套间距。", "standard"),
        ("右腕", "arm", "ext-dock-wrist1", "停靠时右侧腕环与手套间距。", "standard"),
        ("夹取", "cargo", "ext-freight-park", "货箱在托架上，肩肘尚未调节。", "standard"),
        ("离架", "cargoHeld", "ext-grapple", "夹爪与销头接触顶点和径向偏差校验。", "standard"),
        ("调肩", "cargoSwing", "ext-freight-swing", "仅转肩关节时激光仍为琥珀色。", "standard"),
        ("同轴进给", "cargoFeed", "ext-freight-feed", "肩肘双轴到位后光束转绿，自动进给。", "standard"),
        ("锁止", "delivered", "ext-freight-locked", "货箱锁止并开始撤离。", "standard"),
        ("归位", "cargoPark", "ext-freight-return", "机械臂归位，可安全登乘。", "standard"),
    ]),
    ("太阳翼", [
        ("初始偏角", "solar", "ext-solar-start", "第三班初偏 +75°，当前功率 31 W，低于需求与回充线。", "standard"),
        ("扫转", "solarSweep", "ext-solar-motion", "翼面绕固定轴转动，曲线白点跟随实时转角。", "standard"),
        ("对日", "solarAligned", "ext-solar-normal", "偏角归零后 120 W 越过目标线，A 主路可通电。", "standard"),
        ("光伏晶格", "solarAligned", "ext-solar-cells", "光伏玻璃晶格、高光与边框近景。", "standard"),
        ("反向追光", "solar", "ext-solar-joint", "第二班从 −60° 起步，按 +15° 反向追光。", "polar"),
    ]),
    ("热控百叶", [
        ("检查舱盖", "thermalStart", "ext-heat-gate", "第三班初温 32 °C，先开启驱动舱盖。", "standard"),
        ("开盖", "thermal", "ext-heat-service", "开盖至 161°，完整巡检不提前剧透展开/收拢方向。", "standard"),
        ("展开", "heatTrial", "ext-heat-motion", "百叶展开散热，实线记录已发生换热，虚线仅在试错/求助/实测后出现。", "standard"),
        ("达标", "radiatorResult", "ext-heat-blades", "温度稳定在 22 °C，检查百叶铰轴与叶片间隙。", "standard"),
        ("合盖", "thermalClosed", "ext-heat-closed", "舱盖落座后完成第三检查点，锁止灯与 22 °C 读数一致。", "standard"),
        ("低温收拢", "heatTrial", "ext-heat-motion", "第二班初温 7 °C，百叶反向收拢减少散热。", "polar"),
        ("低温达标", "radiatorResult", "ext-heat-result", "收拢后回升至 19 °C，进入 16–26 °C 安全区。", "polar"),
    ]),
    ("阶段二B专项", [
        ("L-02 气路偏置", "l2-skew-left", "l2-skew-right", "B1-01/B1-02：完整巡检隐藏 /目标数字与橙点，改为风压差指针 + 左右 CO2 指示灯（左偏亮左琥珀、右偏亮右琥珀）。", "b1hot"),
        ("L-02 求助与均衡", "l2-help", "l2-balanced", "B1-01/B1-02：点击求助键才显示第 3 层明确风门指引；调平后双 CO2 灯转绿且风压指针居中。", "b1hot"),
        ("B-03 补光灯实物对比", "BioLab-online", "BioLab-online", "B2-02：左为地球摄影路线（P-01 暂卸补光灯，左侧培养箱熄灯）；右为幼苗观察路线（P-01 保留补光，左侧培养箱暖白补光亮起）。", "mix_biolab"),
        ("热控错向偏离与求助", "thermalDenied", "thermalHelp", "B1-03：32 °C 误选收拢触发升温偏离至 35 °C 与锁止拦截；点击热控求助键弹出方向指引且可反向纠偏。", "b1hot"),
        ("腰部挂环与安全钩", "tether-waist", "ext-tether-hook", "B3-05：安全绳锚定航天服腰部金属挂环与双卡锁安全钩，左右低头与工程视角均无穿透面罩。", "b3n2"),
        ("氮气耗尽与腕表", "n2-depleted", "wrist", "B3-07/B3-04：冷气氮气 0% 自动停机并提示最近扶手，仅记 1 次低氮告警；腕表显示氮气与安全返舱入口。", "b3n2"),
        ("四选一仪器诊断", "question0", "question4", "B4-04：F-04 复盘升级为 A/B/C/D 2×2 四选一，顶部实时带出本班供电/热控实测读数。", "standard"),
        ("交接卡共存与未签收", "report", "report-early", "B4-05/B4-09：左为 3/3 完成后科研照片与科学签收章零重叠共存；右为提前返舱仅显示待交接/未签收，不盖签收章。", "mix_report"),
    ]),
]

PAGE = r"""<!doctype html>
<html lang="zh-CN">
<meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>星穹巡检官 · 阶段二 B 双视角审片</title>
<style>
:root{color-scheme:dark;--sky:#92def3;--text:#eff4f1;--ink:#0b1821;--hint:#a4bdcb;--rule:#294555;--brass:#f4b858}
*{box-sizing:border-box}
body{margin:0;background:var(--ink);color:var(--text);font:16px/1.55 "Segoe UI","Microsoft YaHei",sans-serif}
main{width:min(96%,2060px);margin:0 auto;padding:24px 0}
h1,h2,p,figure{margin:0} h1{font-size:clamp(22px,2.3vw,34px);font-weight:600;letter-spacing:.03em}
header,nav,footer,.bar,.switch,figcaption{display:flex;align-items:center;gap:14px;flex-wrap:wrap}
header,footer,figcaption,.bar{justify-content:space-between}
h1 span{font-weight:400;color:var(--hint);font-size:.65em;margin-left:15px}
a{color:var(--sky);text-underline-offset:4px}
a:hover,button:hover{color:white}
nav{margin:18px 0 14px;border-bottom:1px solid var(--rule);gap:clamp(10px,3vw,48px)}
button{font:inherit;cursor:pointer;color:var(--hint);border:0;background:none;padding:7px 0}
nav button{font-weight:600;border-bottom:3px solid transparent}
nav [aria-pressed=true]{border-color:var(--sky);color:var(--text)}
#views{display:grid;grid-template-columns:1fr 1fr;gap:14px}
figcaption{font-size:14px;color:var(--hint);padding:0 0 8px}
figcaption b{color:var(--text);font-weight:500} figcaption span{font-size:13px}
figure a{display:grid;place-items:center;background:black;aspect-ratio:16/9;position:relative}
img{width:100%;height:100%;object-fit:contain;position:absolute;inset:0}
button:focus-visible,a:focus-visible{outline:2px solid var(--brass);outline-offset:3px}
#strip{display:flex;gap:6px;flex-wrap:wrap;margin:18px 0}
#strip button{font-size:15px;background:#162d3c;padding:8px 14px;border-radius:3px}
#strip [aria-pressed=true]{color:var(--ink);background:var(--sky);font-weight:600}
.bar{padding:2px 0 12px}
h2{font-size:22px;font-weight:600}
#count{font-variant-numeric:tabular-nums;color:var(--brass);font-size:15px}
.switch button{border:1px solid #456475;border-radius:4px;padding:5px 14px;color:var(--text)}
.switch button:hover{background:#204559}
#story{display:flex;gap:18px;align-items:center;flex-wrap:wrap}
#note{font-size:16px;line-height:1.75;max-width:74ch;color:var(--text)}
footer,small{font-size:14px;color:var(--hint)}footer{border-top:1px solid var(--rule);padding-top:14px;margin-top:14px}
@media(max-width:820px){main{padding:14px 0;width:94%}nav{margin:10px 0;font-size:14px;gap:12px}#views{grid-template-columns:1fr;gap:12px}
#strip{margin:12px 0}#strip button{padding:6px 10px;font-size:14px}.bar{gap:8px}#story{gap:5px}#note{font-size:15px}h2{font-size:20px}
figcaption{padding-bottom:5px}footer{gap:5px}h1 span{margin-left:8px}}
</style>
<main>
<header><h1>星穹巡检官<span>双视角审片</span></h1><small>阶段二 B　Windows 实机渲染</small></header>
<nav id="tabs" aria-label="任务区段"></nav>
<section id="views">
<figure><figcaption><b id="alabel">玩家视角</b><span id="aname"></span></figcaption><a id="a" target="_blank" rel="noopener"><img id="ai"></a></figure>
<figure><figcaption><b id="blabel">工程机位</b><span id="bname"></span></figcaption><a id="b" target="_blank" rel="noopener"><img id="bi"></a></figure>
</section>
<div id="strip" aria-label="操作阶段"></div>
<div class="bar"><div id="story"><h2 id="heading"></h2><span id="count"></span></div>
<div class="switch"><button id="prev">← 上一组</button><button id="next">下一组 →</button></div></div>
<p id="note" aria-live="polite"></p>
<footer><span>点击画面可查看原图，键盘左右方向键可切换组别。</span><a id="event" target="_blank" rel="noopener">本组日志</a><a href="__COVER__">211 项对照表</a></footer>
</main>
<script>
const groups=__GROUPS__, dirs=__PATHS__, el=id=>document.getElementById(id);
const pairs=groups.flatMap(([name,shots],g)=>shots.map((s,k)=>({g,k,s})));
let current=0;
function menu(id,names,active,callback){
 const box=el(id);
 const focus=box.contains(document.activeElement);
 box.replaceChildren(...names.map((label,i)=>{
 const btn=document.createElement('button');btn.textContent=label;btn.setAttribute('aria-pressed',String(active===i));btn.onclick=()=>callback(i);return btn;
 }));
 if(focus)box.children[active].focus({preventScroll:true});
}
function show(i){
 current=(i+pairs.length)%pairs.length;
 const {g,k,s}=pairs[current], [label,leftFile,rightFile,note,tag]=s;
 menu('tabs',groups.map(v=>v[0]),g,t=>show(pairs.findIndex(p=>p.g===t)));
 menu('strip',groups[g][1].map(v=>v[0]),k,t=>show(current-k+t));
 const leftDir=((tag==='mix_report'||tag==='mix_biolab')?dirs.standard:dirs[tag])+'/';
 const rightDir=(tag==='mix_report'?dirs.b4early:tag==='mix_biolab'?dirs.lite:dirs[tag])+'/';
 const leftImg=el('ai'), rightImg=el('bi');
 el('alabel').textContent=leftFile.startsWith('ext-')?'工程机位':'玩家视角';
 el('blabel').textContent=rightFile.startsWith('ext-')?'工程机位':'对照视角';
 leftImg.alt=label+'左图'; rightImg.alt=label+'右图';
 el('aname').textContent=leftFile+'.png'; el('a').href=leftImg.src=leftDir+leftFile+'.png';
 el('bname').textContent=rightFile+'.png'; el('b').href=rightImg.src=rightDir+rightFile+'.png';
 el('heading').textContent=label; el('note').textContent=note;
 const tagNames={standard:'第3班',polar:'第2班',b1hot:'B1专测',b3n2:'B3专测',mix_report:'B4专测',mix_biolab:'B2对照'};
 el('count').textContent=(tagNames[tag]||tag)+'　'+(current+1)+' / '+pairs.length;
 el('event').href=leftDir+'events.txt';
}
el('prev').onclick=()=>show(current-1);el('next').onclick=()=>show(current+1);
document.addEventListener('keydown',e=>{
 if(e.altKey||e.ctrlKey||e.metaKey)return;
 if(e.key==='ArrowRight'||e.key==='ArrowLeft'){e.preventDefault();show(current+(e.key==='ArrowRight'?1:-1))}
});
show(0);
</script></html>"""


def check_run(folder: Path, expect_shift=None):
    lines = (folder / "events.txt").read_text(encoding="utf-8-sig").splitlines()
    if not lines or not lines[-1].endswith(" FINISHED") or any(" FAIL  " in line for line in lines):
        raise ValueError(f"Incomplete or failed run in {folder}")
    if expect_shift is not None and not any(f"PASS  running shift {expect_shift}" in line for line in lines):
        raise ValueError(f"Expected shift {expect_shift} in {folder}")


def main():
    arg = argparse.ArgumentParser(description=__doc__)
    arg.add_argument("standard", type=Path, help="third-shift canonical validation folder")
    arg.add_argument("polar", type=Path, help="second-shift polar validation folder")
    arg.add_argument("--b1hot", type=Path, default=None, help="B1 hot probe validation folder")
    arg.add_argument("--b3n2", type=Path, default=None, help="B3 N2/waist probe validation folder")
    arg.add_argument("--b4early", type=Path, default=None, help="B4 early return validation folder")
    arg.add_argument("--lite", type=Path, default=None, help="Sprout/Lite validation folder for B-03 grow-light contrast")
    ns = arg.parse_args()

    std = ns.standard.resolve()
    pol = ns.polar.resolve()
    root = std.parent
    check_run(std, expect_shift=2)
    check_run(pol, expect_shift=1)

    folders = {"standard": std, "polar": pol}
    if ns.b1hot:
        f = ns.b1hot.resolve()
        check_run(f)
        folders["b1hot"] = f
    if ns.b3n2:
        f = ns.b3n2.resolve()
        check_run(f)
        folders["b3n2"] = f
    if ns.b4early:
        f = ns.b4early.resolve()
        check_run(f)
        folders["b4early"] = f
    if ns.lite:
        f = ns.lite.resolve()
        check_run(f)
        folders["lite"] = f

    cover = std / "baseline-coverage.csv"
    if not cover.is_file():
        raise FileNotFoundError(cover)

    filtered_groups = []
    for title, rows in SHOTS:
        kept = []
        for row in rows:
            label, left, right, note, tag = row
            if tag == "mix_report":
                if "b4early" not in folders:
                    continue
                lf, rf = folders["standard"] / (left + ".png"), folders["b4early"] / (right + ".png")
            elif tag == "mix_biolab":
                if "lite" not in folders:
                    continue
                lf, rf = folders["standard"] / (left + ".png"), folders["lite"] / (right + ".png")
            else:
                if tag not in folders:
                    continue
                lf, rf = folders[tag] / (left + ".png"), folders[tag] / (right + ".png")
            if not lf.is_file():
                raise FileNotFoundError(lf)
            if not rf.is_file():
                raise FileNotFoundError(rf)
            kept.append(row)
        if kept:
            filtered_groups.append((title, kept))

    rel_paths = {k: v.name for k, v in folders.items()}
    page = PAGE.replace("__GROUPS__", json.dumps(filtered_groups, ensure_ascii=False))
    page = page.replace("__PATHS__", json.dumps(rel_paths, ensure_ascii=False))
    page = page.replace("__COVER__", std.name + "/" + cover.name)
    out = root / "双视角审片_2B.html"
    out.write_text(page, encoding="utf-8")
    print(out, sum(len(rows) for _, rows in filtered_groups), "pairs")


if __name__ == "__main__":
    main()
