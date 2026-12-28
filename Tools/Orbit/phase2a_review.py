"""Offline player/engineering still index for a pair of finished OrbitPilot runs."""
import argparse
import json
from pathlib import Path

# Each pair documents the same operation. The cameras are sampled sequentially.
SHOTS = [
    ("舱内供电", [
        ("欠压", "Power", "power-dark", "P-01 显示 18.6 V。先看主舱顶灯和后方舱环在欠压时的亮度。"),
        ("行程过半", "Power-drag", "contacts-half", "手柄在中段时电路仍断开。观察第四块翘板和转轴。"),
        ("松手回弹", "Power-ready", "contacts-released", "右侧记录松手后的复位，左侧供对照。中途松手不会提交维修。"),
        ("主舱", "Power-online", "power-core", "左侧固定显示合闸后的机柜，右侧按时间依次记录三段供电。先看 P-01 旁的近端灯带。"),
        ("穹顶", "Power-online", "power-dome", "供电波前越过主舱，穹顶支路接通。后舱保持应急照明。"),
        ("后舱", "Power-online", "power-aft", "后舱支路开始恢复。沿用同一台走廊相机，便于直接比较。"),
        ("额定照明", "Power-online", "power-lit", "主舱、穹顶和后舱均已送电，风机达到额定转速。"),
    ]),
    ("近地轨道", [
        ("月面", "lunar", "moon", "在穹顶注视月球可打开 20 倍观测窗。工程机位放大月面，便于检查明暗交界和环形山。"),
        ("太阳", "sun-sighting", "sun", "太阳、舱外主光和太阳翼使用同一方向。右侧为长焦观察画面。"),
        ("大气边缘", "vista", "limb", "穹顶窗外的日照弧线和贴近地球边缘的气辉。"),
        ("极区", "orbital-dusk", "polar", "第二班的高纬航段。沿着地平线寻找微弱绿色帷幕。", 2),
        ("夜侧", "orbital-dusk", "night", "从明暗交界转向夜侧，云层下的城市灯点随遮挡减弱。"),
        ("伴飞星", "vista", "escort", "远处伴飞星在玩家视野中很小，右侧长焦机位展示双翼和航行灯。"),
    ]),
    ("机械臂", [
        ("停靠", "arm", "arm", "抬头对齐脚限位器。观察斜撑和平台连接，以及腕环接缝。"),
        ("左腕", "arm", "dock-wrist0", "侧面投影存在重叠。实际间距见日志中 FootBoard 的手套顶点检测。"),
        ("右腕", "arm", "dock-wrist1", "停靠时的另一侧腕环与手套。工程机位可能拍到第一人称模型的躯干截面。"),
        ("夹取", "cargo", "freight-park", "从脚限位器转向货运控制盒。货箱在托架上，肩肘尚未开始调节。"),
        ("离架", "cargoHeld", "grapple", "观察夹爪与销头。日志逐爪记录接触顶点和径向偏差。"),
        ("调肩", "cargoSwing", "freight-swing", "只转动肩关节时，光束仍为琥珀色。"),
        ("同轴进给", "cargoFeed", "freight-feed", "本班肩 15°、肘 20°。两轴到位后光束转绿，开始自动进给。"),
        ("锁止", "delivered", "freight-locked", "货箱已锁止，机械臂开始撤离。此时仍需等待归位。"),
        ("归位", "cargoPark", "freight-return", "货箱留在接收座，夹爪张开，机械臂返回。此时可以登乘。"),
    ]),
    ("太阳翼", [
        ("初始偏角", "solar", "solar-start", "第三班初始偏角 +75°，按 −15° 向 0° 调整。发电 31 W，距离负载 80 W 加回充预留 32 W 还差 81 W。"),
        ("扫转", "solarSweep", "solar-motion", "翼面绕固定轴转动。曲线白点跟随真实转角，横向白线表示负载与回充之和。"),
        ("对日", "solarAligned", "solar-normal", "偏角归零后发电 120 W，比目标多 8 W。按下 A 主路后在控制盒旁停留 1.4 秒。"),
        ("光伏晶格", "solarAligned", "solar-cells", "工程机位靠近光伏玻璃，观察晶格、高光与边框。"),
        ("反向追光", "solar", "solar-joint", "第二班从 −60° 起步，按 +15° 向 0° 调整。发电 60 W，距离 102 W 目标还差 42 W。", 2),
    ]),
    ("热控百叶", [
        ("检查舱盖", "thermalStart", "heat-gate", "第三班初温 32 °C。先打开驱动舱盖，确认铰链和支座位置。"),
        ("开盖", "thermal", "heat-service", "舱盖打开至 161°，温度尚未进入安全区，锁止受限。"),
        ("展开", "heatTrial", "heat-motion", "六片百叶转动，散热增强。曲线的实线为已完成的换热过程，虚线为预测。"),
        ("达标", "radiatorResult", "heat-blades", "温度稳定在 22 °C。右侧近景检查百叶铰轴和叶片间隙。"),
        ("合盖", "thermalClosed", "heat-closed", "舱盖实际落座后才完成第三个检查点。确认锁止灯、隔热盖复位文字和 22 °C 读数一致。"),
        ("低温收拢", "heatTrial", "heat-motion", "第二班初温 7 °C，百叶反向收拢以减少散热。", 2),
        ("低温达标", "radiatorResult", "heat-result", "收拢后升到 19 °C，进入 16–26 °C 安全区。", 2),
    ]),
]

PAGE = r"""<!doctype html>
<html lang="zh-CN">
<meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>星穹巡检官 · 双视角审片</title>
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
#note{font-size:16px;line-height:1.75;max-width:68ch;color:var(--text)}
footer,small{font-size:14px;color:var(--hint)}footer{border-top:1px solid var(--rule);padding-top:14px;margin-top:14px}
@media(max-width:820px){main{padding:14px 0;width:94%}nav{margin:10px 0;font-size:14px;gap:12px}#views{grid-template-columns:1fr;gap:12px}
#strip{margin:12px 0}#strip button{padding:6px 10px;font-size:14px}.bar{gap:8px}#story{gap:5px}#note{font-size:15px}h2{font-size:20px}
figcaption{padding-bottom:5px}footer{gap:5px}h1 span{margin-left:8px}}
</style>
<main>
<header><h1>星穹巡检官<span>双视角审片</span></h1><small>阶段二 A　Windows 实机渲染</small></header>
<nav id="tabs" aria-label="任务区段"></nav>
<section id="views">
<figure><figcaption><b>玩家视角</b><span id="aname"></span></figcaption><a id="a" target="_blank" rel="noopener"><img id="ai"></a></figure>
<figure><figcaption><b>工程机位</b><span id="bname"></span></figcaption><a id="b" target="_blank" rel="noopener"><img id="bi"></a></figure>
</section>
<div id="strip" aria-label="操作阶段"></div>
<div class="bar"><div id="story"><h2 id="heading"></h2><span id="count"></span></div>
<div class="switch"><button id="prev">← 上一组</button><button id="next">下一组 →</button></div></div>
<p id="note" aria-live="polite"></p>
<footer><span>两台相机分次取样，点击画面可查看原图。键盘方向键可切换组别。</span><a id="event" target="_blank" rel="noopener">本班日志</a><a href="__COVER__">211 项对照表</a></footer>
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
 const {g,k,s}=pairs[current], [label,player,engineer,note,shift=3]=s, folder=dirs[shift]+'/';
 menu('tabs',groups.map(v=>v[0]),g,t=>show(pairs.findIndex(p=>p.g===t)));
 menu('strip',groups[g][1].map(v=>v[0]),k,t=>show(current-k+t));
 for(const [id,file,which] of [['a',player,'玩家'],['b','ext-'+engineer,'工程']]){
 const img=el(id+'i');img.alt=label+'的'+which+'视角';
 el(id+'name').textContent=file+'.png';el(id).href=img.src=folder+file+'.png';
 }
 el('heading').textContent=label; el('note').textContent=note;
 el('count').textContent='第'+shift+'班　'+(current+1)+' / '+pairs.length;
 el('event').href=folder+'events.txt';
}
el('prev').onclick=()=>show(current-1);el('next').onclick=()=>show(current+1);
document.addEventListener('keydown',e=>{
 if(e.altKey||e.ctrlKey||e.metaKey)return;
 if(e.key==='ArrowRight'||e.key==='ArrowLeft'){e.preventDefault();show(current+(e.key==='ArrowRight'?1:-1))}
});
show(0);
</script></html>"""


def main():
    arg = argparse.ArgumentParser(description=__doc__)
    arg.add_argument("standard", type=Path, help="third-shift validation folder")
    arg.add_argument("polar", type=Path, help="second-shift validation folder")
    ns = arg.parse_args()
    root = ns.standard.resolve().parent
    folders = {3: ns.standard.resolve(), 2: ns.polar.resolve()}
    for n, folder in folders.items():
        lines = (folder/"events.txt").read_text(encoding="utf-8-sig").splitlines()
        if (folder.parent != root or not lines[-1].endswith(" FINISHED") or
                any(" FAIL  " in line for line in lines) or not any(
                    f"PASS  running shift {n-1}" in line for line in lines)):
            raise ValueError(f"Check the selected shift and events in {folder}")
    cover = ns.standard/"baseline-coverage.csv"
    if not cover.is_file():
        raise FileNotFoundError(cover)
    for _, group in SHOTS:
        for _, left, right, _, *variant in group:
            folder = folders[variant[0] if variant else 3]
            for filename in (left, "ext-"+right):
                if not (folder/(filename+".png")).is_file():
                    raise FileNotFoundError(folder/(filename+".png"))
    page = PAGE.replace("__GROUPS__",json.dumps(SHOTS,ensure_ascii=False))
    page = page.replace("__PATHS__",json.dumps({k:v.name for k,v in folders.items()}))
    page = page.replace("__COVER__",folders[3].name+"/"+cover.name)
    out = root/"双视角审片.html"
    out.write_text(page,encoding="utf-8")
    print(out, sum(len(rows) for _,rows in SHOTS), "pairs")


if __name__ == "__main__":
    main()
