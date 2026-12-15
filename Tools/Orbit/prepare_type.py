"""Build the OFL licensed dashboard face. Usage: python Tools/Orbit/prepare_type.py"""
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from fontTools.subset import Options,Subsetter
import urllib.request,shutil
root=Path(__file__).resolve().parents[2]
cache=root/'Builds/OrbitVerification/Typeface'
cache.mkdir(parents=True,exist_ok=True)
for local,remote in [('OFL.txt','OFL.txt'),('NotoSansSC.ttf','NotoSansSC%5Bwght%5D.ttf')]:
    if not (cache/local).is_file():
        urllib.request.urlretrieve('https://raw.githubusercontent.com/google/fonts/main/ofl/notosanssc/'+remote,cache/local)
dst=root/'Assets/_Project/Dawn/Resources/Orbit'
font=TTFont(cache/'NotoSansSC.ttf')
# Retain GB2312 and every character actually referenced by a station script or voice cue.
chars=set(range(32,127))|set(range(160,384))|set(range(0x2000,0x2600))|set(range(0x3000,0x3040))|set(range(0xff01,0xff61))
chars.update(map(ord,bytes(j for i in range(0xb0,0xf8) for k in range(0xa1,0xff) for j in(i,k)).decode('gb2312','ignore')))
for ext in ('*.cs','*.txt','*.tsv'):
    for p in (root/'Assets/_Project').rglob(ext):
        if p.stat().st_size<2000000:chars.update(map(ord,p.read_text(encoding='utf-8',errors='ignore')))
opt=Options()
opt.name_IDs=['*']
sub=Subsetter(options=opt)
sub.populate(unicodes=chars)
sub.subset(font)
instantiateVariableFont(font,{'wght':540},inplace=True)
for rec in font['name'].names:
    if rec.nameID in (1,2,3,4,6,16,17,25):
        name={1:'Orbital Sans SC',2:'Regular',3:'Orbital Sans SC 1',4:'Orbital Sans SC',6:'OrbitalSansSC',16:'Orbital Sans SC',17:'Regular',25:'OrbitalSansSC'}[rec.nameID]
        rec.string=name.encode(rec.getEncoding())
# TMP uses the horizontal header metrics for line spacing.
font['hhea'].ascent=920
font['hhea'].descent=-185
font['hhea'].lineGap=0
font.save(dst/'OrbitalSansSC.ttf')
shutil.copyfile(cache/'OFL.txt',dst/'OrbitalSansSC-OFL.txt')
print('subset',len(font.getBestCmap()),'characters')