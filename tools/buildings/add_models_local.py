"""Add new models without the art archive (2026-12-15). add_models.py rebuilds the atlas layout from every source
model in the archive to prove it is unchanged; this does without the archive: it finds each texture a new model
uses in the committed BuildingAtlas.png at a slot some committed model already uses, and refuses if one is
missing. The atlas is not touched.
  python add_models_local.py <folder of new .pkl from batch.py> <Assets/MarbleIron/Art/Buildings>"""
import sys, os, glob, json, pickle, numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import export, mimesh
NEW, ART = sys.argv[1], sys.argv[2]
atlas = np.asarray(Image.open(ART + '/BuildingAtlas.png').convert('RGBA'))
H, W = atlas.shape[:2]
slots = set()
for f in glob.glob(ART + '/Models/*.mimesh'):
    for r in np.unique(mimesh.read(f)['rect'], axis=0): slots.add(tuple(float(x) for x in r))
def pixels(r):
    u, v, w, h = r; ix = int(round(u * W)); iw = int(round(w * W)); ih = int(round(h * H)); iy = H - int(round(v * H)) - ih
    return ix, iy, iw, ih
def find(im):
    a = np.asarray(im.convert('RGBA')); h, w = a.shape[:2]
    for r in slots:
        ix, iy, iw, ih = pixels(r)
        if (iw, ih) == (w, h) and np.array_equal(atlas[iy:iy + h, ix:ix + w], a): return r
    return None
new = [pickle.load(open(f, 'rb')) for f in sorted(glob.glob(NEW + '/*.pkl'))]
rects = {'white': find(Image.new('RGBA', (8, 8), (255, 255, 255, 255)))}
assert rects['white'] is not None, 'white slot not found'
for d in new:
    for h, im in d['textures'].items():
        if h in rects: continue
        r = find(im); assert r is not None, (d['name'], 'texture not in the committed atlas', h); rects[h] = r
cat = json.load(open(ART + '/catalog.json'))
byid = {m['id']: i for i, m in enumerate(cat['models'])}
for d in new:
    v, t, bmin, bmax = export.export_model(d, rects, f"{ART}/Models/{d['name']}.mimesh")
    ext = bmax - bmin; fp = int(max(1, round(max(ext[0], ext[2]))))
    e = dict(id=d['name'], category=export.category(d['name']), footprint=fp, triangles=t, vertices=v, trianglesOriginal=d['before'], source=d['rel'],
             boundsMin=[round(float(x), 4) for x in bmin], boundsMax=[round(float(x), 4) for x in bmax])
    if d['name'] in byid: cat['models'][byid[d['name']]] = e
    else: cat['models'].append(e)
    print(d['name'], e['category'], 'footprint', fp, 'triangles', t)
cat['models'].sort(key=lambda m: m['id'])
json.dump(cat, open(ART + '/catalog.json', 'w'), indent=1)
print('catalog models', len(cat['models']))
