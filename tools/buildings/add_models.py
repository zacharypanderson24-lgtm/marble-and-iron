"""Add newly reduced models without re-reducing the whole archive and without changing the shared atlas.
  python add_models.py <source workspace> <folder of new .pkl from batch.py> <Assets/MarbleIron/Art/Buildings>
Rebuilds the atlas layout from the textures of every source model (cheap: no reduction), checks that it is
byte-identical to the committed BuildingAtlas.png, then writes the new .mimesh files and merges them into
catalog.json (replacing entries with the same id). A new model may only use textures already in the atlas,
which holds for anything built from the archive's own materials folders; otherwise run the full export.py."""
import sys, os, glob, json, pickle, numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
SRC, NEW, ART = os.path.join(os.path.abspath(sys.argv[1]), ''), sys.argv[2], sys.argv[3]
os.environ['MI_SOURCE'] = SRC
import batch, glbio, export
textures = {}
for rel, name in batch.jobs():
    for p in glbio.load(SRC + rel):
        if p['tex'] is not None: textures[p['texhash']] = p['tex']
new = [pickle.load(open(f, 'rb')) for f in sorted(glob.glob(NEW + '/*.pkl'))]
for d in new:
    missing = set(d['textures']) - set(textures)
    assert not missing, (d['name'], 'texture not in the atlas sources', missing)
# Only textures used by the committed models define the atlas: drop ones that only the new models use (none, by the check above).
old_ids = {m['id'] for m in json.load(open(ART + '/catalog.json'))['models']}
atlas_tex = {}
for rel, name in batch.jobs():
    if name in old_ids:
        for p in glbio.load(SRC + rel):
            if p['tex'] is not None: atlas_tex[p['texhash']] = p['tex']
for d in new:
    extra = set(d['textures']) - set(atlas_tex)
    assert not extra, (d['name'], 'uses a texture the committed atlas does not hold', extra)
atlas, rects = export.build_atlas(atlas_tex)
ref = np.asarray(Image.open(ART + '/BuildingAtlas.png').convert('RGBA'))
assert np.array_equal(np.asarray(atlas), ref), 'atlas layout differs from the committed BuildingAtlas.png'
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
