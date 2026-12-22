from PIL import Image, ImageDraw
import sys
S=1024
im=Image.new('RGBA',(S,S),(0,0,0,0)); d=ImageDraw.Draw(im)
d.rounded_rectangle((32,240,S-32,S-240),radius=272,fill=(76,194,122,255))
r=208; cx=S-32-272; d.ellipse((cx-r,S//2-r,cx+r,S//2+r),fill=(244,245,246,255))
im.save(sys.argv[1],sizes=[(16,16),(20,20),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
