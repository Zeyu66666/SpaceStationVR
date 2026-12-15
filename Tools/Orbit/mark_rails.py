"""Print the two-way EVA rail numbers on one opaque atlas. Uses the OFL cockpit typeface."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
out=Path(__file__).resolve().parents[2]/'Assets/_Project/Dawn/Resources/Orbit'
im=Image.new("RGB",(1024,1024),"#0E1822")
d=ImageDraw.Draw(im)
face=str(out/'OrbitalSansSC.ttf')
large=ImageFont.truetype(face,125)
small=ImageFont.truetype(face,26)
for i in range(12):
    x,y=i%4*256,i//4*192
    ink="#F7F4E5"
    stripe="#FFB645" if i<8 else "#60D4E2" if i<10 else "#CDDF86"
    d.rectangle([x,y,x+255,y+191],fill="#16232E")
    d.rectangle([x+8,y+7,x+247,y+47],fill=stripe)
    d.text((x+128,y+24),"E V A    /    "+("AX" if i<8 else "ST" if i<10 else "PT"),font=small,anchor='mm',fill="#101E29",stroke_width=1)
    d.text((x+128,y+103),str(i+1).zfill(2),font=large,anchor='mm',fill=ink,stroke_width=3)
    for s in (-1,1):
        xx=x+128+s*103
        for j in range(3):
            d.polygon([(xx-8,y+80+23*j),(xx+8,y+80+23*j),(xx+8,y+69+23*j),(xx-8,y+69+23*j)],fill=stripe)
    d.rectangle((x+54,y+166,x+202,y+170),fill=ink)
im.save(out/'RailMarks.png')
