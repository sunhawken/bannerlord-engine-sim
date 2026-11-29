"""mk_hud.py - split the user's HP bar art (hud/hp_art_source.webp) into the pieces the in-game HUD needs:
  ModuleData/hud/cirith_hp_frame.png  - the whole art (head + HP diamond + frame) with the light "fill" part of the bar replaced by the empty dark track
  ModuleData/hud/cirith_hp_fill.png   - the fill (cream gradient) as a strip the size of the whole track; the HUD stretches it horizontally to the current health
  ModuleData/hud/cirith_hp_layout.txt - normalised track rectangle inside the cropped frame + aspect ratio (for CirithHud.cs)
usage: python mk_hud.py [--width 1024]"""
import argparse, os, numpy as np
from PIL import Image
ap = argparse.ArgumentParser(); ap.add_argument('--width', type=int, default=1024); a = ap.parse_args()
im = Image.open('hud/hp_art_source.webp').convert('RGBA'); arr = np.asarray(im).copy()
ys, xs = np.where(arr[:, :, 3] > 8); X0, X1, Y0, Y1 = xs.min(), xs.max() + 1, ys.min(), ys.max() + 1          # content bbox
# track interior (found by inspection of the art): rows 422..456, columns 232..1864; the fill occupies the left part (cream) up to x~711
TY0, TY1, TX0, TX1 = 422, 457, 232, 1864
fill_end = 711
col_track = arr[TY0:TY1, 1200, :].copy()                                  # empty-track cross-section
col_fill = arr[TY0:TY1, 400, :].copy()                                    # filled cross-section
frame = arr.copy()
track = np.zeros((TY1 - TY0, TX1 - TX0, 4), np.uint8)          # the empty dark track as its own strip (drawn UNDER the fill)
for x in range(TX1 - TX0): track[:, x, :] = arr[TY0:TY1, 1200 if TX0 + x < fill_end + 1 or True else TX0 + x, :]
track[:, TX1 - TX0 - 40:, :] = arr[TY0:TY1, TX1 - 40:TX1, :]  # keep the real right-hand cap of the track
track[:, :, 3] = 255
frame[TY0:TY1, TX0:TX1, 3] = 0                                  # window in the frame: track + fill show through
fill = np.zeros((TY1 - TY0, TX1 - TX0, 4), np.uint8)
for x in range(TX1 - TX0): fill[:, x, :] = col_fill
fill[:, :, 3] = 255
def crop_scale(img, box, w):
    c = Image.fromarray(img).crop(box); h = round(c.size[1] * w / c.size[0]); return c.resize((w, h), Image.LANCZOS)
out = os.path.join('CirithSim', 'module', 'ModuleData', 'hud'); os.makedirs(out, exist_ok=True)
tr_img = Image.fromarray(track)
fr = crop_scale(frame, (X0, Y0, X1, Y1), a.width); fr.save(os.path.join(out, 'cirith_hp_frame.png'))
sc = a.width / (X1 - X0); fw, fh = 1024, 32       # power-of-two strips (the engine ignored the 848x18 / 848x24 ones); the HUD stretches them over the track
Image.fromarray(fill).resize((fw, fh), Image.LANCZOS).save(os.path.join(out, 'cirith_hp_fill.png')); tr_img.resize((fw, fh), Image.LANCZOS).save(os.path.join(out, 'cirith_hp_track.png'))
import struct
for nm in ('frame', 'fill', 'track'):                       # raw RGBA copies (w,h header) for CreateFromByteArray: CreateFromMemory shares one texture between equal-sized images
    im2 = Image.open(os.path.join(out, 'cirith_hp_%s.png' % nm)).convert('RGBA'); open(os.path.join(out, 'cirith_hp_%s.rgba' % nm), 'wb').write(struct.pack('<ii', im2.size[0], im2.size[1]) + im2.tobytes())
cw, ch = X1 - X0, Y1 - Y0
open(os.path.join(out, 'cirith_hp_layout.txt'), 'w').write('aspect %.5f\ntrack %.5f %.5f %.5f %.5f\n' % (cw / ch, (TX0 - X0) / cw, (TY0 - Y0) / ch, (TX1 - X0) / cw, (TY1 - Y0) / ch))
print('frame', fr.size, 'fill', (fw, fh), 'layout', open(os.path.join(out, 'cirith_hp_layout.txt')).read().replace('\n', ' | '))
