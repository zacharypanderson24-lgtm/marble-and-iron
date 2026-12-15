"""Step 1: reduce every source GLB.  python batch.py <source workspace folder> <output folder for .pkl files>"""
import sys, os, re, glob, pickle, time
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from multiprocessing import Pool
W=os.path.join(os.path.abspath(sys.argv[1]),'') if __name__=='__main__' else os.environ.get('MI_SOURCE','')
OUT=sys.argv[2] if __name__=='__main__' else os.environ.get('MI_REDUCED','')
def title(s): return ''.join(w[:1].upper()+w[1:] for w in s.split('_'))
def ident(rel):
    p=rel.split('/')
    if p[0]=='town_work' and p[1]=='residential':
        grp,var=p[2],p[3]
        if grp.startswith('1x1'):
            lvl,letter,*rest=var.split('_'); return f"res_1x1_L{ {'I':1,'II':2}[lvl] }_{letter}_{title('_'.join(rest))}"
        lvl={'II':2,'III':3,'IV':4}[grp.split('_')[-1]]; letter,*rest=var.split('_'); return f"res_2x2_L{lvl}_{letter}_{title('_'.join(rest))}"
    if p[0]=='town_work' and p[1]=='apartments':
        var=p[3]
        if p[2]=='2x2_level_I': letter,*rest=var.split('_'); return f"apt_setA_L1_{letter}_{title('_'.join(rest))}"
        letter,lvl,*rest=var.split('_'); return f"apt_setB_L{ {'I':1,'II':2,'III':3}[lvl] }_{letter}_{title('_'.join(rest))}"
    if p[0]=='insula_washcourt': return 'apt_setA_L1_E_Washcourt'
    if p[0]=='civic': return 'civ_3x3_Forum'
    if p[0]=='industrial_3x3':
        if p[1]=='mine' and p[2].startswith('slope'): return f"ind_MinePatch_{title(p[2])}"
        return {'quarry':'ind_3x3_Quarry','lumberyard':'ind_3x3_Lumberyard','mine':'ind_3x3_MineExterior'}[p[1]]
    if p[0]=='farm_revision_v4': return 'agr_2x2_Farmhouse'
    if p[0]=='agriculture': return f"agr_field_{p[2].split('_')[1]}_{p[3].split('_')[1]}"
    if p[0]=='forest_v5': return f"tree_{title(p[1])}_{p[2][:-4]}"
    if p[0]=='public_works_v1':
        if p[1]=='defences':
            if p[2] in ('palisade','tower','stone_wall','stone_tower'):
                return f"def_1x1_{ {'palisade':'Palisade','tower':'WallTower','stone_wall':'StoneWall','stone_tower':'StoneTower'}[p[2]] }_{p[3][5:]}"
            return f"def_1x1_{title(p[2])}"
        if p[1]=='military':
            if p[2] in ('ditch','rampart'): return f"def_1x1_{title(p[2])}_{p[3][5:]}"
            return {'ballista':'def_2x2_Ballista','armory':'def_2x2_Armory','mil_granary':'def_2x2_MilitaryGranary',
                    'harbour_tower':'def_2x2_HarbourTower','principia':'def_3x3_Principia'}[p[2]]
        if p[1]=='food':
            if p[2]=='pasture': return f"agr_pasture_{p[3][-2:]}"
            if p[2]=='herd': return f"agr_herd_{title(p[3][5:])}"
            if p[2] in ('vineyard','olivegrove'): return f"agr_{p[3]}"
            return {'livestock_farm':'agr_2x2_LivestockFarm','fishing_hut':'agr_2x2_FishingHut','hunting_lodge':'agr_2x2_HuntingLodge','gatherer_hut':'agr_1x1_GathererHut'}[p[2]]
        if p[1]=='water':   # D50
            if p[2]=='aqueduct': return f"civ_1x1_Aqueduct_{p[3][5:]}"
            return {'springhouse':'civ_2x2_SpringHouse','fountain':'civ_1x1_Fountain','cistern':'civ_2x2_Cistern'}[p[2]]
        if p[1]=='commerce':
            return {'harbour':'com_3x3_Harbour','market':'com_2x2_Market','caravanserai':'com_3x3_Caravanserai','shipyard':'com_3x3_Shipyard',
                    'coaster':'ship_Coaster','merchantman':'ship_Merchantman','galley':'ship_Galley'}[p[2]]
        return {'bloomery':'ind_2x2_Bloomery','woodyard':'ind_2x2_Woodyard','stoneyard':'ind_2x2_Stoneyard','strongroom':'ind_2x2_Strongroom','sawmill':'ind_2x2_Sawmill','well':'civ_1x1_Well','temple':'civ_2x2_Temple','granary':'ind_2x2_Granary','warehouse':'ind_2x2_Warehouse',
                'healer':'civ_2x2_Healer','taxoffice':'civ_2x2_TaxOffice','baths':'civ_3x3_Baths','theatre':'civ_3x3_Theatre',
                'pottery':'ind_2x2_Pottery','weaver':'ind_2x2_Weaver','winepress':'ind_2x2_WinePress','olivepress':'ind_2x2_OlivePress'}[p[1]]
def jobs():
    pats=['town_work/residential/*/*/merchant_house_textured.glb','town_work/apartments/*/*/merchant_house_textured.glb',
          'insula_washcourt/E_washcourt/*.glb','civic/3x3/forum/*.glb','industrial_3x3/quarry/*.glb','industrial_3x3/lumberyard/*.glb',
          'industrial_3x3/mine/mine_exterior.glb','industrial_3x3/mine/slope_*/mine_patch.glb','farm_revision_v4/farmhouse_revised_nodirt.glb',
          'agriculture/1x1/*/*/*.glb','forest_v5/*/*.glb',
          'public_works_v1/*/*.glb','public_works_v1/defences/*/*.glb','public_works_v1/defences/*/*/*.glb',
          'public_works_v1/military/*/*.glb','public_works_v1/military/*/*/*.glb',
          'public_works_v1/commerce/*/*.glb','public_works_v1/water/*/*.glb','public_works_v1/water/*/*/*.glb','public_works_v1/food/*/*.glb','public_works_v1/food/*/*/*.glb']
    out=[]
    for pt in pats: out+=sorted(glob.glob(W+pt))
    return [(f[len(W):],ident(f[len(W):])) for f in out]
def work(job):
    rel,name=job
    import glbio, reduce
    if os.path.exists(f'{OUT}/{name}.pkl'): return name,'cached'
    t=time.time(); prims=glbio.load(W+rel)
    if name.startswith('tree_'):
        import numpy as np
        for p in prims:   # trees are authored Y-up; everything else is Z-up
            q=p['pos'].copy(); p['pos']=np.stack([q[...,0],-q[...,2],q[...,1]],-1)
    try: red=reduce.reduce(prims, small_pieces=name.startswith('agr_field'))
    except Exception as e: return name,'FAILED',repr(e)[:200]
    n0=sum(len(p['pos']) for p in prims); n1=sum(len(p['pos']) for p in red)
    for p in red: p['tex']=None if p['tex'] is None else p['tex'].copy()
    texs={p['texhash']:p['tex'] for p in red if p['tex'] is not None}
    for p in red: p['tex']=None
    pickle.dump(dict(rel=rel,name=name,prims=red,textures=texs,before=n0,after=n1),open(f'{OUT}/{name}.pkl','wb'))
    return name,n0,n1,round(time.time()-t,1)
if __name__=='__main__':
    os.environ['MI_SOURCE']=W; os.environ['MI_REDUCED']=OUT   # for the worker processes
    os.makedirs(OUT,exist_ok=True); J=jobs()
    names=[n for _,n in J]; assert len(set(names))==len(names), [n for n in names if names.count(n)>1]
    print(len(J),'models')
    with Pool(2) as pool:
        for r in pool.imap_unordered(work,J): print(*r, flush=True)
