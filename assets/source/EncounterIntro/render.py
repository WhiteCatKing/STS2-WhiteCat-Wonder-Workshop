import hashlib, random, sys
from pathlib import Path

# Pass the path of a checkout of RXLX-CHINA/EndfieldTextGenerator (171603f).
sys.path.insert(0, str(Path(sys.argv[1]).resolve() / 'Endfild_Text_Generator'))
import backend
root = Path(__file__).resolve().parents[2] / 'runtime/images/EncounterIntro'
random.seed(17)
# The generator selects its Latin font even for full-width Chinese punctuation.
han = backend.is_chinese_char
backend.is_chinese_char = lambda c: han(c) or c in '？！' or c.islower()
for line in Path(__file__).with_name('titles.tsv').read_text('utf8').splitlines():
    _, title, *extra = line.split('\t')
    second = extra[0] if extra else ''
    key = hashlib.sha256((title + '\n' + second).encode()).hexdigest()[:16]
    if '--missing' in sys.argv and (root / (key+'.png')).exists():
        continue
    image = backend.generate_image(1920, 1080, title, second,
                                   sub_text_enabled=True, shadow_enabled=True)
    # Crop symmetrically to preserve the original screen center and shadow offset.
    l,t,r,b = image.getbbox()
    x,y = min(l,1920-r),min(t,1080-b)
    # A very wide shadow may span the canvas, but no lettering may be clipped.
    box = image.getchannel('A').point(lambda a: 255 if a > 21 else 0).getbbox()
    assert 0 < box[0] < box[2] < 1920 and 0 < box[1] < box[3] < 1080, title
    light, alpha = image.convert('LA').split()
    light = light.point(lambda v: 255 if v == 255 else (164 if v else 0))
    image = backend.Image.merge('LA', (light,alpha))
    image.crop((x,y,1920-x,1080-y)).save(root / (key+'.png'))
if '--missing' not in sys.argv or not (root / 'shadow.png').exists():
    shadow,_,_ = backend.create_ellipse_shadow(480,180,0.08)
    shadow.convert('LA').save(root / 'shadow.png')
