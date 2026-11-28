from PIL import Image
import shutil, os
src = r"E:\PCL-YT\logo-src\logo-yt-transparent.png"
dst = r"E:\YTLauncher\src\YTLauncher.App\Assets"
im = Image.open(src).convert("RGBA")
im.resize((96,96), Image.LANCZOS).save(os.path.join(dst, "logo-yt-96.png"))
im.resize((256,256), Image.LANCZOS).save(os.path.join(dst, "logo-yt-256.png"))
im.resize((256,256), Image.LANCZOS).save(os.path.join(dst, "app.ico"), format="ICO",
    sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
print("已生成:", [f for f in ("logo-yt-96.png","logo-yt-256.png","app.ico") if os.path.exists(os.path.join(dst,f))])
