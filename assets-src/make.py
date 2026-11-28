import os
from PIL import Image, ImageDraw, ImageFilter

dst = r"E:\YTLauncher\assets-src"
proj = r"E:\YTLauncher\src\YTLauncher.App\Assets"

im = Image.open(os.path.join(dst, "ytl-logo.bin")).convert("RGBA")
w, h = im.size

# 只把与边缘相连的白色背景扣掉，保留圆标内部白色
work = im.convert("RGB")
mark = (0, 255, 0)
for xy in [(0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1)]:
    ImageDraw.floodfill(work, xy, mark, thresh=40)
pw = work.load()
mask = Image.new("L", (w, h), 255)
pm = mask.load()
for y in range(h):
    for x in range(w):
        if pw[x, y] == mark:
            pm[x, y] = 0
mask = mask.filter(ImageFilter.GaussianBlur(0.6))
im.putalpha(mask)

# 裁掉透明边
bbox = im.getbbox()
if bbox:
    im = im.crop(bbox)

im.save(os.path.join(dst, "ytl-transparent.png"))

# 标题栏小图（保留透明）
im.resize((96, 96), Image.LANCZOS).save(os.path.join(proj, "logo-ytl-96.png"))
im.resize((256, 256), Image.LANCZOS).save(os.path.join(proj, "logo-ytl-256.png"))
# 应用图标（透明多尺寸）
im.resize((256, 256), Image.LANCZOS).save(os.path.join(proj, "app.ico"), format="ICO",
    sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])

check = Image.open(os.path.join(proj, "logo-ytl-96.png")).convert("RGBA")
print("四角 alpha:", check.getpixel((0,0)), check.getpixel((95,0)), check.getpixel((0,95)), check.getpixel((95,95)))
print("生成:", [(f, os.path.getsize(os.path.join(proj,f))) for f in ("logo-ytl-96.png","logo-ytl-256.png","app.ico")])
