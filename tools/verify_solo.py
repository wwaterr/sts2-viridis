"""Verify the installed solo pack, including the card IDs and both languages."""
from pathlib import Path
from pck_verify import read_pck
import re, sys, hashlib, json, collections
root=Path(__file__).resolve().parents[1]
folder=Path(sys.argv[1]) if len(sys.argv)>1 else root/'dist/Viridis'
start,end,entries,buf=read_pck(folder/'Viridis.pck')
assets={'Viridis/'+f.relative_to(root/'assets').as_posix():f.read_bytes() for f in (root/'assets').rglob('*') if f.is_file()}
assert len(entries)==len(assets)==len(set(t[0] for t in entries))
for k,o,size,h,_ in entries:
    assert start+o+size<=end and buf[start+o:start+o+size]==assets[k] and hashlib.md5(assets[k]).digest()==h,k
    if k.endswith(('.tres','.tscn','.spatlas','.import')):
        for dep in re.findall(r'res://(Viridis/[^"\s\]]+)',assets[k].decode('utf-8')):
            if k.endswith('.spatlas') and dep.endswith('.atlas'):
                # Spine embeds the source atlas text; source_path is editor provenance.
                assert json.loads(assets[k])['atlas_data']
            else:
                assert dep in assets or dep+'.import' in assets,dep
texts={k:json.loads(d.decode('utf-8-sig')) for k,d in assets.items() if k.endswith('.json')}
src='\n'.join(f.read_text(encoding='utf-8-sig') for f in (root/'src').rglob('*.cs'))
assert not re.search(r'PolarityStance|StanceThreshold|MaxPolarityStacks|StanceKeyword|PolarityBarUI|OnStanceChanged|TryBlockCard|AntiStompVigor',src)
for path,loc in texts.items():
    if '/localization/' in path:
        assert not re.search(r'黑听|黑子|姿态|串子|上限7|_STANCE\.|\bstances?\b|\b7 stacks\b',json.dumps(loc,ensure_ascii=False),re.I),path
pool=texts['Viridis/data/card_pools.json']['pool2']
assert len(pool)==len(set(pool))==113
registered=re.findall(r'\[RegisterCard\(typeof\(\w+\), StableEntryStem = "Fusion(\w+)"\)\](?:\s*\[.*?\])*\s*public sealed class (\w+)',src)
assert len(registered)==len(set(registered))==139,len(registered)
rarities=collections.Counter()
types=collections.Counter()
for stem,name in registered:
    assert stem==name
    snake=re.sub(r'(?<!^)(?=[A-Z])','_',stem)
    for lang in ('zhs','eng'):
        table=texts[f'Viridis/localization/{lang}/cards.json']
        for field in ('title','description','smartDescription'):
            key='VIRIDIS_CARD_FUSION_'+snake.upper()+'.'+field
            assert key in table,key
    assert assets['Viridis/images/cards/'+snake.lower()+'.ctex'].startswith(b'GST2')
    body=src.split('public sealed class '+name+' ',1)[1].split('\n}',1)[0]
    if name in pool and 'MultiplayerOnly' not in body:
        t,r=re.search(r'base\([^,\n]+,\s*CardType\.(\w+),\s*CardRarity\.(\w+)',body).groups()
        if r in ('Common','Uncommon','Rare'):
            rarities[r]+=1
            types[t]+=1
assert rarities=={'Common':21,'Uncommon':40,'Rare':24},rarities
assert types=={'Attack':29,'Skill':39,'Power':17},types
assert not set(pool)&{'ViewerVigorOption','ViewerBlockOption'}
assert (folder/'Viridis.dll').read_bytes()==(root/'bin/Release/net9.0/Viridis.dll').read_bytes()
for key in ('Viridis.json','README.txt'):
    assert (folder/key).read_bytes()==(root/key).read_bytes()
print('PASS',len(entries),'assets,',len(registered),'IDs including 2 UI choices, 85 rewards',rarities,types)
