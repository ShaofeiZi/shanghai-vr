"""Render original street lettering for the Unity restoration. Input: Noto Sans SC (OFL)."""
from pathlib import Path
import argparse
import random
from PIL import Image, ImageDraw, ImageFont

parser = argparse.ArgumentParser()
parser.add_argument("font", type=Path)
args = parser.parse_args()
dest = Path(__file__).resolve().parents[1] / "unity-project/Assets/ShanghaiVR/Textures/props/period-signs.png"
im = Image.new("RGB", (1024, 1024))
rng = random.Random(1937)
horizontal = [
    ("大北電報公司", "GREAT NORTHERN TELEGRAPH", "#242f36", "#f0c986"),
    ("匯豐銀行", "THE HONGKONG AND SHANGHAI BANK", "#47362c", "#ecd3a1"),
    ("中國銀行", "BANK OF CHINA", "#274039", "#ecdaad"),
    ("跑馬場", "RACE COURSE", "#f0e1bd", "#3b5141"),
    ("聯合教堂", "UNION CHURCH", "#38434c", "#f3e9ca"),
    ("白渡橋", "GARDEN BRIDGE", "#263f43", "#e3dfce"),
    ("江海關碼頭", "LANDING STAGE", "#334650", "#efe4cc"),
    ("福州路", "FOOCHOW ROAD", "#243f58", "#e3e3d1"),
]
vertical = [
    ("大北電報", "#d3bd91", "#303838"), ("綢緞莊", "#732e28", "#f1daac"),
    ("南北貨", "#263c3d", "#f2d79a"), ("茶葉行", "#e5d6b6", "#354538"),
    ("大藥房", "#e5d8b8", "#702e29"), ("鐘錶行", "#303d52", "#ebd8af"),
    ("公共電話", "#28483d", "#e1d4af"), ("碼頭貨棧", "#514339", "#eedeb8"),
]
def font(size):
    f=ImageFont.truetype(str(args.font),size)
    try: f.set_variation_by_axes([650])
    except (OSError, AttributeError): pass
    return f

def plate(size,bg,fg):
    p=Image.new("RGB",size,bg); d=ImageDraw.Draw(p); w,h=size
    for inset,width in [(5,2),(11,1)]:
        d.rectangle((inset,inset,w-1-inset,h-1-inset),outline=fg,width=width)
    for x in (6,w-7):
        for y in (6,h-7): d.ellipse((x-2,y-2,x+2,y+2),fill="#544e43")
    return p,d

def weather(p):
    from PIL import ImageChops
    noise=Image.frombytes("L",p.size,bytes(rng.randrange(222,256) for _ in range(p.width*p.height))).convert("RGB")
    return ImageChops.multiply(p,noise)

for i,(title,english,bg,fg) in enumerate(horizontal):
    p,d=plate((512,128),bg,fg)
    d.text((256,49),title,font=font(55),fill=fg,anchor="mm",stroke_width=0)
    d.text((256,95),english,font=font(15),fill=fg,anchor="mm")
    im.paste(weather(p),(i%2*512,i//2*128))
for i,(title,bg,fg) in enumerate(vertical):
    p,d=plate((128,512),bg,fg)
    for j,ch in enumerate(title):
        d.text((64,256+(j-(len(title)-1)/2)*102),ch,font=font(73),fill=fg,anchor="mm")
    im.paste(weather(p),(128*i,512))
im.save(dest,optimize=True)
print(dest)
