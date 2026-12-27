"""Verify the installed solo pack, including the card IDs and both languages."""
from pathlib import Path
from pck_verify import read_pck
import argparse, re, hashlib, json, collections
import xml.etree.ElementTree as ET
root=Path(__file__).resolve().parents[1]
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('folder',type=Path,nargs='?',default=root/'dist/Viridis')
parser.add_argument('--assets-only',action='store_true',help='Verify the packed assets without a local DLL build')
args=parser.parse_args()
folder=args.folder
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
def read_json(path, data):
    def unique(pairs):
        obj={}
        for key,value in pairs:
            assert key not in obj, f'{path}: duplicate key {key}'
            obj[key]=value
        return obj
    return json.loads(data.decode('utf-8-sig'),object_pairs_hook=unique)

texts={k:read_json(k,d) for k,d in assets.items() if k.endswith('.json')}
src='\n'.join(f.read_text(encoding='utf-8-sig') for f in (root/'src').rglob('*.cs'))
assert not re.search(r'PolarityStance|StanceThreshold|MaxPolarityStacks|StanceKeyword|PolarityBarUI|OnStanceChanged|TryBlockCard|AntiStompVigor',src)
for path,loc in texts.items():
    if '/localization/' in path:
        assert not re.search(r'黑听|黑子|姿态|串子|上限7|_STANCE\.|\bstances?\b|\b7 stacks\b',json.dumps(loc,ensure_ascii=False),re.I),path
languages=[]
for lang in ('zhs','eng'):
    prefix=f'Viridis/localization/{lang}/'
    languages.append({k[len(prefix):]:set(v) for k,v in texts.items() if k.startswith(prefix)})
    assert texts[prefix+'card_keywords.json']['VIRIDIS_CULTIVATE_FUSION_PILE.empty'].strip()
assert languages[0]==languages[1], 'Language files or translation keys differ'
assert assets['Viridis/images/ui/energy_orb_icon.png'].startswith(b'\x89PNG\r\n\x1a\n')
pool=texts['Viridis/data/card_pools.json']['pool2']
assert len(pool)==len(set(pool))==125
registered=re.findall(r'\[RegisterCard\(typeof\(\w+\), StableEntryStem = "Fusion(\w+)"\)\](?:\s*\[.*?\])*\s*public sealed class (\w+)',src)
assert len(registered)==len(set(registered))==136,len(registered)
missing=set(pool)-{stem for stem,_ in registered}
assert not missing, f'Unknown cards in pool: {sorted(missing)}'
alt_root='Viridis/images/cards_alt/'
active_art={re.sub(r'(?<!^)(?=[A-Z])','_',name).lower() for _,name in registered}
for k,asset in assets.items():
    if k.startswith(alt_root) and k.endswith('.ctex'):
        assert Path(k).stem in active_art and asset.startswith(b'GST2'),k
for lang in ('zhs','eng'):
    powers=texts[f'Viridis/localization/{lang}/powers.json']
    for field in ('title','description'):
        assert powers['VIRIDIS_POWER_FUSION_MYCORRHIZAL_NETWORK_POWER.'+field].strip()
        assert powers['VIRIDIS_POWER_FUSION_ROOT_NETWORK_POWER.'+field].strip()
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
            if field=='title':
                assert table[key].strip(),key
    assert assets['Viridis/images/cards/'+snake.lower()+'.ctex'].startswith(b'GST2')
    body=src.split('public sealed class '+name+' ',1)[1].split('\n}',1)[0]
    if name in pool and 'MultiplayerOnly' not in body:
        t,r=re.search(r'base\([^,\n]+,\s*CardType\.(\w+),\s*CardRarity\.(\w+)',body).groups()
        if r in ('Common','Uncommon','Rare'):
            rarities[r]+=1
            types[t]+=1
assert rarities=={'Common':23,'Uncommon':42,'Rare':26},rarities
# Visible powers must resolve both combat and tooltip icons. Hidden counters have no UI.
for name,base,body in re.findall(r'public sealed class (\w+Power) : ([^\n]+)\n\{(.*?)\n\}',src,re.S):
    if 'IsVisibleInternal => false' in body or 'PowerAssetProfile AssetProfile' in body:
        continue
    assert base=='CultivatePowerBase' and f'nameof({name}) =>' in src, f'Missing power icon: {name}'
for icon in set(re.findall(r'(?:\{Root\}/|images/powers/)(\w+\.ctex)',src)):
    assert assets['Viridis/images/powers/'+icon].startswith(b'GST2'),icon
assert assets['Viridis/images/ui/cultivate_pile.ctex'].startswith(b'GST2')
assert types=={'Attack':30,'Skill':42,'Power':19},types
assert not set(pool)&{'ViewerVigorOption','ViewerBlockOption'}
version=read_json('Viridis.json',(root/'Viridis.json').read_bytes())['version']
assert version==ET.parse(root/'Viridis.csproj').findtext('./PropertyGroup/Version'), 'Project and manifest versions differ'
for doc in ('README.md','README.txt','CHANGELOG.md'):
    intro=(root/doc).read_text(encoding='utf-8-sig').splitlines()[:5]
    assert any(version in line for line in intro), f'{doc}: missing current version {version} in introduction'
if not args.assets_only:
    assert (folder/'Viridis.dll').read_bytes()==(root/'bin/Release/net9.0/Viridis.dll').read_bytes()
    for key in ('Viridis.json','README.txt'):
        assert (folder/key).read_bytes()==(root/key).read_bytes()
print('PASS', 'assets-only' if args.assets_only else 'full',version,len(entries),'assets,',len(registered),'IDs including 2 UI choices, 91 rewards',rarities,types)
