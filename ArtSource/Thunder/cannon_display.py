"""Bake the eight pages of the passenger's monochrome ammunition display (Pillow)."""
from pathlib import Path
import sys
from PIL import Image, ImageDraw, ImageFont

PROJECT_FONT = (Path(__file__).resolve().parents[2] / "AztecTrials/Assets/TextMesh Pro"
                / "Resources/Fonts & Materials/static/NotoSansJP-Bold.ttf")

def bake(path, typeface=PROJECT_FONT):
    atlas = Image.new("RGB", (512, 512))
    def font(size):
        return ImageFont.truetype(str(typeface), size)
    lime,dim = (180,239,66), (66,89,46)
    for page in range(8):
        im=Image.new("RGB",(256,128),(10,16,11)); d=ImageDraw.Draw(im)
        d.rounded_rectangle((2,2,253,125),radius=7,outline=(35,51,31),width=2)
        d.text((12,7),"30 MM   /   MAG",font=font(15),fill=lime)
        d.line((12,31,244,31),fill=dim,width=2)
        count = page+1 if page<5 else 0
        # Two seven-segment digits stay readable at oblique angles.
        for x,num in [(13,0),(49,count)]:
            segments=[[(5,0),(23,0),(26,3),(22,6),(6,6),(2,3)],
                      [(24,6),(29,3),(28,22),(25,25),(22,22)],
                      [(23,29),(26,26),(28,29),(26,48),(21,45)],
                      [(3,47),(20,47),(25,50),(21,53),(2,53),(0,50)],
                      [(0,29),(4,26),(6,29),(4,44),(0,48)],
                      [(2,7),(6,5),(8,8),(7,22),(4,25),(1,22)],
                      [(5,24),(22,24),(25,27),(21,30),(6,30),(2,27)]]
            active=["abcdef","bc","abdeg","abcdg","bcfg","acdfg"][num]
            for k,poly in enumerate(segments):
                d.polygon([(x+u,39+v) for u,v in poly],fill=lime if "abcdefg"[k] in active else (23,32,19))
        d.text((91,44),"READY" if page<5 else "RELOADING",font=font(20),fill=lime if page<5 else (244,182,71))
        d.text((92,74),"ROUNDS  /  05" if page<5 else "FEED CYCLE",font=font(13),fill=(142,183,75))
        filled=count if page<5 else (1,3,5)[page-5]
        for j in range(5):
            xx=13+j*47
            d.polygon([(xx,112),(xx+3,101),(xx+40,101),(xx+37,112)],fill=lime if j<filled else (34,48,26))
        atlas.paste(im,(256*(page%2),128*(page//2)))
    atlas.save(path,optimize=True)

if __name__ == "__main__":
    bake(Path(sys.argv[1]), Path(sys.argv[2]) if len(sys.argv) > 2 else PROJECT_FONT)

