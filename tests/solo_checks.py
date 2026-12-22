"""Compile the production turn, stack and damage handlers against small deterministic game doubles."""
import json, os, re, subprocess, tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def source(file):
    return (root/'src'/file).read_text(encoding='utf-8-sig')
def span(text, start, end):
    i=text.index(start)
    return text[i:text.index(end,i)]
def body(file,name):
    text=source(file)
    i=text.index('class '+name+' ')
    return text[i:text.index('\n}',i)+2]
script=r'''
[Flags] enum ValueProp { Unblockable=2, Unpowered=4, Move=8, IsAoe=64 }
record LocString(string File, string Key) {
    public string GetFormattedText()=>TitleData.Text[Key];
}
static class TitleData {
    public static readonly Dictionary<string,string> Text =
        System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(System.IO.File.ReadAllText("cards.json"))!;
}
record TitleId(string Entry);
class TitleBase(string key) {
    public TitleId Id=new(key);
    public bool IsUpgraded;
    public virtual string Title=>TitleData.Text[Id.Entry+".title"]+(IsUpgraded?"+":"");
}
class MountainHedge():CultivateCard("VIRIDIS_CARD_FUSION_MOUNTAIN_HEDGE") {
    static string PortraitFor(Type type)=>"res://Viridis/images/cards/mountain_hedge.ctex";
    HEDGE_ART
}
class Mabaoer():CultivateCard("VIRIDIS_CARD_FUSION_MABAOER") {}
class ModEntry { public const string ModId="Viridis"; }
class ModDataStore {
    public static ViridisConfigData? Data;
    public static ModDataStore For(string id)=>new();
    public T Get<T>(string key)=>(T)(object)(Data??throw new InvalidOperationException());
}
class PlayerChoiceContext {}
record ModelId(int Number);
class CardModel { public bool IsUpgraded {get;set;} public State? Pile {get;set;} public ModelId Id=new(1); public bool Owned=true; }
enum ModelVisibility { NotSeen, Visible }
static class ModelDb { public static CardModel[] AllCards = [new(),new(){Id=new(2),Owned=false}]; }
static class CompendiumScope { public static bool IsViridis(CardModel c)=>c.Owned; }
static partial class ViridisSettings {
    public static CompendiumDebugMode CompendiumMode;
    public static bool _initialized;
    const string DataKey="test";
}
class RedSuperChat : CardModel {}
class Planting {
    public int SourceId, TargetRarity, X, Count=1, SourceRarity;
    public int? CultivatedOnTurn, TargetedHarvestId;
    public CardModel? ReadyCard;
    public Planting(){}
    public Planting(int source,int target,int x,int n,int rarity,bool upgraded,string title){
        SourceId=source;TargetRarity=target;X=x;Count=n;SourceRarity=rarity;
    }
    public bool IsReady; public bool Permanent; public int TurnsLeft; }
class State {
    public List<Creature> Enemies=new();
    public int TurnNumber=1;
    public State Hand=>this;
    public List<CardModel> Cards=new();
}
class Player {
    public Bellows? Wind;
    public T? GetRelic<T>() where T:class=>Wind as T;
    public string Sequence="";
    public State PlayerCombatState=new();
    public Creature Creature;
    public Player(){Creature=new(){Player=this};}
}
class Creature {
    public State? CombatState;
    public object? Monster;
    public int Block;
    public bool IsAlive=true;
    public int Vigor;
    public int Side;
    public Player? Player;
    public Dictionary<Type,Power> Powers=new();
    public T? GetPower<T>() where T:Power => Powers.GetValueOrDefault(typeof(T)) as T;
}
class Power {
    public Creature Owner=null!;
    public int Amount;
    public void SetAmount(int n)=>Amount=n;
    public void Flash(){}
}
class FusionHypeCounterPower : Power {}
class FusionTempStrengthPower : Power {}
class FusionEssentialFlirtingPower : Power {}
class FusionCoinStreamPower : Power {public Task OnHypeGained(int n)=>Task.CompletedTask;}
static class TaskHelper {public static void RunSafely(Task t)=>t.GetAwaiter().GetResult();}
static class HypeCounterUI {public static void Refresh(Player? p){}}
static class LeafCompanion {public static void Dive(Player p){}}
record CardPlay(Player Player, Creature? Target=null) {
    public CardModel Card=new();
}
class Joy:CardModel {}
class ThornsPower:Power {}
class CurlUpPower:Power {}
class LouseProgenitor {
    public bool Curled;
    public const string curlSfx="curl",curlTrigger="Curl";
}
static class CreatureCmd {
    public static Task TriggerAnim(Creature c,string trigger,float delay)=>Task.CompletedTask;
    public static Task GainBlock(Creature c,int n,ValueProp props,CardPlay? play){c.Block+=n;return Task.CompletedTask;}
}
static class Log {public static void Error(string message)=>throw new Exception(message);public static void Info(string message){}}
static class SfxCmd {public static void Play(string sound){}}
static class AttackProps {public static bool IsPoweredAttack(this ValueProp v)=>v==ValueProp.Move;}
class VigorPower {}
class DamageData { public DamageData Damage=>this; public int BaseValue=RESIN_BASE; public void UpgradeValueBy(decimal n)=>BaseValue+=(int)n; }
class ResinModel {
    public int DamageDealt;
    public bool Lethal;
    public DamageData DynamicVars=new();
    public Task Hit(PlayerChoiceContext ctx,CardPlay play,Creature target,int damage){
        DamageDealt+=damage;
        if(Lethal)target.IsAlive=false;
        return Task.CompletedTask;
    }
    public Task Apply<T>(PlayerChoiceContext ctx,CardPlay play,Creature target,int amount){
        if(DamageDealt==0)throw new Exception("Vigor before attack");
        target.Vigor+=amount;return Task.CompletedTask;
    }
}
enum CombatSide { Player, Enemy }
class FusionFarmerFormPower:Power {}
static class CultivatePileUI { public static void CancelActivePlay(){} public static void Refresh(Player p){} }
static class CultivateFlags {
    public static bool Enabled=true;
    public static bool CanCultivate(Player p)=>Enabled;
}
static class PlayerCmd {
    public static int Energy,Ends;
    public static Task GainEnergy(int n,Player p){Energy+=n;return Task.CompletedTask;}
    public static void EndTurn(Player p,bool canBackOut){if(canBackOut)throw new Exception();Ends++;}
}
class Bellows {}
static class CardPileCmd {
    public static Task Draw(PlayerChoiceContext ctx,decimal count,Player p) {
        p.Sequence+="D"+count;return Task.CompletedTask;
    }
}
static class CultivateSystem {
    public static Task CultivateFromHand(PlayerChoiceContext ctx,Player p,object source) {
        p.Sequence+="C";return Task.CompletedTask;
    }
    public static List<CardModel> Planted=new();
    public static Task Cultivate(PlayerChoiceContext ctx,Player p,CardModel card){
        Planted.Add(card);card.Pile?.Cards.Remove(card);card.Pile=null;
        return Task.CompletedTask;
    }
    public static int Grown,HarvestCalls;
    public static Task Grow(PlayerChoiceContext ctx,Player p,int n){Grown+=n;return Task.CompletedTask;}
    static string PlantingTitle(CardModel card)=>"test";
    static CardModel CreateReadyCard(Player player,Planting p)=>new();
    public static int Discarded,PermanentTriggers;
    public static Task AutoHarvestReadyToDiscard(PlayerChoiceContext ctx,Player p,Field f){
        Discarded+=f.Pending.RemoveAll(x=>x.IsReady);return Task.CompletedTask;
    }
    public static Task TriggerPermanents(PlayerChoiceContext ctx,Player p,Field f){
        PermanentTriggers++;return Task.CompletedTask;
    }
    READY_HANDLERS
}
static class PowerCmd {
    public static Task Remove(Power p){p.Owner.Powers.Remove(p.GetType());return Task.CompletedTask;}
    public static Task Apply<T>(PlayerChoiceContext ctx, Creature c, decimal n,Creature owner,CardModel? card) where T:Power,new(){
        var x=c.GetPower<T>()??new T{Owner=c};
        x.Amount+=(int)n;c.Powers[typeof(T)]=x;return Task.CompletedTask;
    }
}
record DamageResult(int TotalDamage,int BlockedDamage,int UnblockedDamage);
'''
for file,name in [('Cards/NewHypeCards.cs','FusionLikeYouPower'),('Powers/YellowRosePower.cs','FusionYellowRosePower')]:
    effect=body(file,name)
    script+='class '+name+':Power {\n'+effect[effect.index('public override async Task AfterCardPlayed'):].replace('public override','public')+'\n'
curl=span(source('Hype/HypeCounterPower.cs'),'    // Track real plays','    public override Task AfterSideTurnEnd')
script+='class CurlChecks:Power {\n'+curl.replace('public override','public')+'}\n'
like=body('Cards/NewHypeCards.cs','LikeYou')
assert 'CardType.Power' in like and 'CardKeyword.Exhaust' not in like and 'GainKaozi' not in like
assert 'i < 2' in like and 'CardCmd.Upgrade(joy' in like and 'Apply<FusionLikeYouPower>' in like
assert 'CardType.Attack' in body('Cards/NewHypeCards.cs','HateYou')
script+=source('Hype/SoloRules.cs').split('namespace Viridis.Hype;')[1]
h=source('Hype/HypeSystem.cs')
script+=span(h,'public static class HypeSystem','    internal static string LeafMood').replace('public static class','static class')
script+=span(h,'    public static void Add(','    public static void RefreshPolarityDependents(')
script+='static void RefreshPolarityDependents(Player? p){}\n'
script+=h[h.index('    public static async Task GainKaozi('):]
for name in ('AntiStomp','Kaozi'):
    s=source('Hype/'+name+'Power.cs')
    script+='class Fusion'+name+'Power:Power{\n'+span(s,'    public override '+('Task AfterDamageReceived' if name=='AntiStomp' else 'async Task AfterPlayerTurnStart('),'    public override async Task AfterPowerAmountChanged').replace('public override','public')+'}\n'
smug=body('Powers/ReworkPowers.cs','FusionSmugVillagerPower')
script+='class FusionSmugVillagerPower:Power{\n'+span(smug,'public int UpgradedStacks','    public override LocString')
script+=smug[smug.index('private int _lastHarvest'):].replace('public override','public')+'\n'
bud=body('Cards/UncommonCards.cs','FlowerBud')
assert 'new IntVar("BudDamage", 4m)' in bud and 'DynamicVars["BudDamage"].UpgradeValueBy(2m)' in bud
assert 'DynamicVars["BudDamage"].BaseValue' in bud and 'DamageVar(' not in bud
resin=body('Cards/PayoffCards.cs','ResinShell')
for name,var,start,upgrade in [('LeafLitter','Block',9,4),('ResinShell','Damage',20,5)]:
    card=resin if name=='ResinShell' else body('Cards/UncommonCards.cs',name)
    assert f'new {var}Var({start}m,' in card and f'DynamicVars.{var}.UpgradeValueBy({upgrade}m)' in card
    if name=='LeafLitter': assert 'base(2, CardType.Skill' in card
script=script.replace('RESIN_BASE',re.search(r'DamageVar\((\d+)m',resin)[1])
script+='class ResinShell:ResinModel{\n'+resin[resin.index('    protected override async Task OnPlay'):].replace('protected override','public')+'\n'
script+='class Underworked:CardModel{\n'+span(body('Cards/ReworkCards2.cs','Underworked'),'    protected override async Task OnPlay','    protected override void OnUpgrade').replace('protected override','public')+'}\n'
mature=span(source('Cultivate/CultivateSystem.cs'),'    public static Task<int> MatureAll','    private static CardModel? CreateReadyCard')
script=script.replace('READY_HANDLERS',mature.replace('FusionCultivateFieldPower','Field').replace('int maturedCrops = 0;', 'HarvestCalls++;int maturedCrops = 0;'))
script+='class Field:Power{public List<Planting> Pending=new();\n'+span(source('Cultivate/CultivateFieldPower.cs'),'    public override Task BeforeSideTurnEndVeryEarly','\n}').replace('public override','public')+'\n}\n'
settings=source('Config/ViridisSettings.cs')
script+=span(settings,'public enum CardArtSet','public static class ViridisSettings')
script+='static partial class ViridisSettings {\n'+span(settings,'    public static bool StreamerMode','    public static CardArtSet CurrentCardArtSet')+'}\n'
script+='class CultivateCard(string key):TitleBase(key){\n'+span(source('Cards/CultivateCard.cs'),'    public override string Title','    // 手动打出')+'}\n'
hedge=body('Cards/AncientCards.cs','MountainHedge')
script=script.replace('HEDGE_ART',span(hedge,'internal const string SpecialPortrait','public override CardAssetProfile'))
for folder in ('cards','cards_special'):
    data=(root/'assets/images'/folder/'mountain_hedge.ctex').read_bytes()
    assert data[:4]==b'GST2' and data[8:16]==bytes.fromhex('40030000e0040000')
relic=source('Relics/GardeningRelic.cs')
script+='class GardenCheck(Player Owner, bool EveryTurn){\n'+relic[relic.index('    private object? _lastCombat'):].replace('public override','public')
for suffix,flag in [('', 'false'),('Upgraded','true')]:
    assert 'EveryTurn => '+flag in source('Relics/GardeningTools'+suffix+'.cs')
grid=span(source('Patches/CompendiumAllSeenPatch.cs'),'public static class CompendiumCardLibraryAllSeenPatch','/// <summary>')
script+='\n'.join(line for line in grid.replace('public static class','static class').splitlines() if not line.strip().startswith('[Harmony'))
# A discarded NCard can be reused for an unrelated card on the next draw.
flight=span(source('Cultivate/ReadyHandUI.cs'),'internal static void FlyToDiscard','public static bool IsReadyHolder')
assert not re.search(r'visual\.(ZIndex|ZAsRelative|MouseFilter)\s*=',flight)
assert 'vfx.AddChild(visual)' in flight and 'vfx.AddChild(flight)' in flight
song=body('Cards/CommonCards3.cs','SingAnywhere')
assert 'CardCmd.PreviewCardPileAdd(result, 0.4f)' in song
seed=body('Cards/StarterCards.cs','TinySeed')
upgrade=span(seed,'protected override void OnUpgrade()', 'private async Task Trigger')
script+=r'''
class SeedTest {
    public class Stat(decimal value) {
        public decimal Value=value;
        public void UpgradeValueBy(decimal delta)=>Value+=delta;
    }
    public int CurrentUpgradeLevel;
    public (Stat Damage, Stat Block) DynamicVars=(new Stat(DAMAGE_BASE),new Stat(BLOCK_BASE));
'''.replace('DAMAGE_BASE',re.search(r'new DamageVar\((\d+m),',seed)[1]).replace('BLOCK_BASE',re.search(r'new BlockVar\((\d+m),',seed)[1])
script+=upgrade.replace('protected override','public')+'}\n'
mean=body('Cards/ReworkCards2.cs','HowCouldPeopleBeSoMean')
assert mean.index('EnqueueOptionalHandCultivate(ctx, play.Player, 2, this)') < mean.index('FlushHandCultivateBatchNow') < mean.index('SelectPlantingsAny')
for lang in ('eng','zhs'):
    cards=json.loads((root/'assets/localization'/lang/'cards.json').read_text(encoding='utf-8-sig'))
    for suffix in ('.description','.smartDescription'):
        for stem in ('TINY_SEED','VINE_ENTANGLE'):
            assert 'green]' not in cards['VIRIDIS_CARD_FUSION_'+stem+suffix]
        assert ('至多2张' if lang=='zhs' else 'up to 2 cards') in cards['VIRIDIS_CARD_FUSION_HOW_COULD_PEOPLE_BE_SO_MEAN'+suffix]
script+=r'''
class Check {
    static int checks;
    static void Eq(int x,int y,string name){if(x!=y)throw new Exception($"{name}: {x} != {y}");checks++;}
    static async Task Main(){
        var seed=new SeedTest();
        foreach(int expectedValue in new[]{4,6,9}){
            if(expectedValue!=4){seed.CurrentUpgradeLevel++; seed.OnUpgrade();}
            Eq((int)seed.DynamicVars.Damage.Value,expectedValue,"seed damage");
            Eq((int)seed.DynamicVars.Block.Value,expectedValue,"seed block");
        }
        static ViridisConfigData Read(string json) =>
            System.Text.Json.JsonSerializer.Deserialize<ViridisConfigData>(json)!;
        var old=Read("""{"CardArtSet":1,"AllowMultiplayerCardsInCultivate":true,"ShowIsolatedSongCardsInLibrary":true}""");
        void CheckArt(bool special) => Eq(MountainHedge.CurrentPortrait==
            "res://Viridis/images/"+(special?"cards_special":"cards")+"/mountain_hedge.ctex"?1:0,1,"hedge portrait");
        var hedge=new MountainHedge();var melon=new Mabaoer();
        void Name(TitleBase card,string expected)=>Eq(card.Title==expected?1:0,1,expected);
        ModDataStore.Data=new ViridisConfigData{StreamerMode=false};
        Name(hedge,"山绿篱");CheckArt(false);
        ViridisSettings._initialized=true;ModDataStore.Data=null;
        Name(melon,"马瓟儿");
        ModDataStore.Data=Read("{}");Name(hedge,"山绿篱");CheckArt(false);Name(melon,"马瓟儿");
        ModDataStore.Data=old;Name(hedge,"山绿篱");CheckArt(false);Name(melon,"马瓟儿");
        old.StreamerMode=false;
        ModDataStore.Data=Read(System.Text.Json.JsonSerializer.Serialize(old));
        Name(hedge,"长叶冻绿");CheckArt(true);Name(melon,"老鼠拉冬瓜");
        Name(new CultivateCard("VIRIDIS_CARD_FUSION_RESIN_SHELL"),"树脂！！！");
        hedge.IsUpgraded=melon.IsUpgraded=true;
        Name(hedge,"长叶冻绿+");Name(melon,"老鼠拉冬瓜+");
        old.StreamerMode=true;
        ModDataStore.Data=Read(System.Text.Json.JsonSerializer.Serialize(old));
        Name(hedge,"山绿篱+");CheckArt(false);Name(melon,"马瓟儿+");
        Eq((int)old.CompendiumMode,1,"button-only settings default to visible");
        Eq((int)Read("""{"CompendiumAllSeen":false}""").CompendiumMode,0,"legacy progress");
        Eq((int)Read("""{"CompendiumAllSeen":true}""").CompendiumMode,1,"legacy visible");
        Eq((int)Read("""{"CompendiumMode":2,"CompendiumAllSeen":true}""").CompendiumMode,2,"new mode wins");
        Eq((int)Read("""{"CompendiumMode":99}""").CompendiumMode,1,"invalid mode");
        foreach(var mode in Enum.GetValues<CompendiumDebugMode>()){
            old.CompendiumMode=mode;
            old=Read(System.Text.Json.JsonSerializer.Serialize(old));
            Eq((int)old.CompendiumMode,(int)mode,"compendium restart");
            ViridisSettings.CompendiumMode=old.CompendiumMode;
            var seen=new HashSet<ModelId>{new(2)};
            if(mode==CompendiumDebugMode.AllUnseen)seen.Add(new(1));
            CompendiumCardLibraryAllSeenPatch.AfterRefreshVisibility(seen);
            Eq(seen.Contains(new(1))?1:0,mode==CompendiumDebugMode.AllSeen?1:0,"grid after restart");
            Eq(seen.Contains(new(2))?1:0,1,"unrelated discovery");
            var visibility=mode==CompendiumDebugMode.AllUnseen?ModelVisibility.Visible:ModelVisibility.NotSeen;
            CompendiumCardLibraryAllSeenPatch.AfterGetCardVisibility(ModelDb.AllCards[0],ref visibility);
            Eq((int)visibility,mode==CompendiumDebugMode.AllSeen?1:0,"card face");
            var foreign=ModelVisibility.NotSeen;
            CompendiumCardLibraryAllSeenPatch.AfterGetCardVisibility(ModelDb.AllCards[1],ref foreign);
            Eq((int)foreign,0,"other mod face");
            Eq(old.CardArtSet==CardArtSet.Alternate && old.AllowMultiplayerCardsInCultivate && old.ShowIsolatedSongCardsInLibrary?1:0,1,"other preferences");
        }
        var ctx=new PlayerChoiceContext();var p=new Player();var c=p.Creature;
        var resin=new ResinShell();var victim=new Creature();
        await resin.OnPlay(ctx,new(p,victim));
        Eq(resin.DamageDealt,20,"resin still hits without stacks");
        Eq(c.Vigor+victim.Vigor,0,"no free vigor");
        resin.OnUpgrade();resin.DamageDealt=0;await resin.OnPlay(ctx,new(p,victim));
        Eq(resin.DamageDealt,25,"resin upgraded hit");
        await PowerCmd.Apply<FusionHypeCounterPower>(ctx,c,0,c,null);
        int A()=>HypeSystem.AntiStompStacks(p);
        int K()=>HypeSystem.KaoziStacks(p);
        int V()=>HypeSystem.GetAmount(p);
        await HypeSystem.GainKaozi(ctx,p,7);
        await HypeSystem.GainKaozi(ctx,p,7);
        Eq(K(),14,"double past seven");
        await c.GetPower<FusionKaoziPower>()!.AfterPlayerTurnStart(ctx,p);
        Eq(K(),13,"kaozi decay"); Eq(V(),14,"kaozi viewers");
        await HypeSystem.GainAntiStomp(ctx,p,6);Eq(K(),7,"partial cancel");Eq(A(),0,"partial no negative");
        await HypeSystem.GainAntiStomp(ctx,p,20);Eq(A(),13,"cross zero");Eq(K(),0,"old removed");
        await HypeSystem.GainAntiStomp(ctx,p,100);Eq(A(),113,"anti stack");
        await resin.OnPlay(ctx,new(p,victim));
        Eq(c.Vigor,113,"resin owner");Eq(victim.Vigor,113,"resin target");
        resin.Lethal=true;await resin.OnPlay(ctx,new(p,victim));
        Eq(c.Vigor,226,"resin on lethal");Eq(victim.Vigor,113,"skip dead enemy");Eq(A(),113,"stacks kept");
        var power=c.GetPower<FusionAntiStompPower>()!;
        await power.AfterPlayerTurnStartLate(ctx,p);Eq(A(),112,"anti decay");Eq(V(),14,"no start bonus");
        var enemy=new Creature{Side=1};
        Task Hit(Creature? from,ValueProp prop,int hp,int block=0)=>power.AfterDamageReceived(ctx,c,new(hp+block,block,hp),prop,from,null);
        await Hit(enemy,ValueProp.Move,0,9);Eq(V(),70,"fully blocked");
        await Hit(enemy,ValueProp.Move,3,2);await Hit(enemy,ValueProp.Move|ValueProp.IsAoe,1);Eq(V(),182,"each hit");
        await Hit(enemy,ValueProp.Move,0);await Hit(c,ValueProp.Move,3);await Hit(null,ValueProp.Move,1);
        await Hit(enemy,ValueProp.Unblockable,3);await Hit(enemy,ValueProp.Unpowered,2);await Hit(enemy,ValueProp.Move|ValueProp.Unblockable,2);
        Eq(V(),462,"self and other damage count, zero ignored");
        power.SetAmount(3);
        await Hit(c,ValueProp.Unpowered,1);await Hit(c,ValueProp.Unpowered,1);
        Eq(V(),464,"each hit rounds down independently");
        power.SetAmount(1);await Hit(c,ValueProp.Unpowered,1);Eq(V(),464,"one stack gives zero");
        power.SetAmount(112);
        p.PlayerCombatState.Cards.Add(new RedSuperChat());await Hit(enemy,ValueProp.Move,5);
        Eq(V(),464,"red sc");p.PlayerCombatState.Cards.Clear();
        Eq(SoloRules.Exchange(HypeSystem.ConsumeViewer(p),true),467,"upgraded exchange");Eq(V(),0,"spent");
        Eq(SoloRules.Exchange(8,false),8,"normal exchange");Eq(SoloRules.Exchange(0,true),3,"empty upgrade");
        Eq(await HypeSystem.ClearPolarity(ctx,p),112,"clear for heal");Eq(A()+K(),0,"cleared");
        await HypeSystem.GainAntiStomp(ctx,p,23);await HypeSystem.GainKaozi(ctx,p,23);Eq(A()+K(),0,"exact cancel");
        await PowerCmd.Apply<FusionEssentialFlirtingPower>(ctx,c,1,c,null);
        await HypeSystem.GainAntiStomp(ctx,p,18);Eq(K(),18,"conversion");Eq(A(),0,"converted anti");
        var plant=new FusionSmugVillagerPower{Owner=c,Amount=1};
        async Task Harvest()=>await plant.OnHarvested(ctx,p,new());
        await plant.OnHarvested(ctx,new Player(),new());Eq(PlayerCmd.Energy,0,"other player");
        await Harvest();await Harvest();Eq(PlayerCmd.Energy,1,"normal first only");
        plant.Amount=2;plant.UpgradedStacks=1;await Harvest();Eq(PlayerCmd.Energy,1,"no extra triggers");
        p.PlayerCombatState.TurnNumber++;await Harvest();Eq(PlayerCmd.Energy,3,"mixed first");
        await Harvest();Eq(PlayerCmd.Energy,4,"mixed second");
        await Harvest();Eq(PlayerCmd.Energy,4,"mixed third");
        plant.UpgradedStacks=2;p.PlayerCombatState.TurnNumber++;
        await Harvest();await Harvest();await Harvest();Eq(PlayerCmd.Energy,8,"two upgraded");
        var hand=p.PlayerCombatState.Hand;hand.Cards.Clear();
        var work=new Underworked{Pile=new()};var one=new CardModel{Pile=hand};var two=new CardModel{Pile=hand};
        hand.Cards.AddRange([one,two]);await work.OnPlay(ctx,new(p));
        Eq(CultivateSystem.Planted.SequenceEqual([work,one,two])?1:0,1,"self then full hand");
        Eq(PlayerCmd.Ends,1,"end after hand");
        work=new(){Pile=new()};await work.OnPlay(ctx,new(p));Eq(CultivateSystem.Planted.Count,4,"only self");
        CultivateFlags.Enabled=false;await work.OnPlay(ctx,new(p));Eq(CultivateSystem.Planted.Count,4,"blocked");
        Eq(PlayerCmd.Ends,3,"end even if blocked");
        var field=new Field{Owner=c,Pending=[new(){TurnsLeft=3},new(){Permanent=true,TurnsLeft=3}]};
        await field.AfterPlayerTurnStart(ctx,p);Eq(CultivateSystem.HarvestCalls,1,"ordinary start");
        await PowerCmd.Apply<FusionFarmerFormPower>(ctx,c,2,c,null);
        await field.BeforeSideTurnEndVeryEarly(ctx,CombatSide.Player,[c]);
        Eq(field.Pending[0].TurnsLeft,2,"only normal countdown");Eq(field.Pending[1].TurnsLeft,3,"permanent");
        await field.AfterPlayerTurnStart(ctx,p);Eq(CultivateSystem.Grown,2,"stacked start growth");
        Eq(CultivateSystem.HarvestCalls,1,"no duplicate harvest");
        var ready=new Field{Owner=c,Pending=[new(){TurnsLeft=1},new(){Permanent=true},new(){TurnsLeft=2}]};
        await ready.BeforeSideTurnEndVeryEarly(ctx,CombatSide.Player,[c]);
        Eq(ready.Pending.Count(x=>x.IsReady),0,"wait for start");
        Eq(await CultivateSystem.MatureAll(ctx,p,ready),1,"one matured crop");
        Eq(ready.Pending.Count(x=>x.IsReady && x.ReadyCard!=null),3,"farmer extra products");
        Eq(await CultivateSystem.MatureAll(ctx,p,ready),0,"no duplicate maturity");
        await ready.AfterSideTurnEnd(ctx,CombatSide.Player,[victim]);
        Eq(CultivateSystem.Discarded,0,"skip ally end");
        await ready.AfterSideTurnEnd(ctx,CombatSide.Player,[c]);
        Eq(CultivateSystem.Discarded,3,"only ready cards to discard");
        Eq(CultivateSystem.PermanentTriggers,1,"permanent trigger");
        Eq(ready.Pending.Count,2,"growing and permanent kept");
        var gardener=new Player();
        var joy=new CardPlay(gardener){Card=new Joy()};
        var like=new FusionLikeYouPower{Owner=gardener.Creature,Amount=2};
        await like.AfterCardPlayed(ctx,new(gardener));
        await like.AfterCardPlayed(ctx,new(p){Card=new Joy()});
        Eq(HypeSystem.KaoziStacks(gardener),0,"unrelated and ally cards");
        await like.AfterCardPlayed(ctx,joy);
        Eq(HypeSystem.KaoziStacks(gardener),2,"stacked joy");
        var rose=new FusionYellowRosePower{Owner=gardener.Creature,Amount=1};
        await rose.AfterCardPlayed(ctx,joy);
        rose.Amount=2;await rose.AfterCardPlayed(ctx,new(gardener));await rose.AfterCardPlayed(ctx,new(p));
        Eq(gardener.Creature.GetPower<ThornsPower>()!.Amount,3,"all own cards");
        var bug=new LouseProgenitor();
        var louseTarget=new Creature{Monster=bug};
        c.CombatState=new State{Enemies=[louseTarget]};
        var guard=new CurlChecks{Owner=c};
        var whip=new CardPlay(p,louseTarget);
        Task HitBug(ValueProp prop)=>guard.AfterDamageGiven(ctx,c,new(4,0,4),prop,louseTarget,whip.Card);
        await PowerCmd.Apply<CurlUpPower>(ctx,louseTarget,14,louseTarget,null);
        await HitBug(ValueProp.Move);
        await guard.BeforeCardPlayed(whip);await HitBug(ValueProp.Unpowered);
        await guard.AfterCardPlayedLate(ctx,whip);Eq(louseTarget.Block,0,"passive hits");
        await guard.BeforeCardPlayed(whip);await HitBug(ValueProp.Move);
        await PowerCmd.Remove(louseTarget.GetPower<CurlUpPower>()!);
        await guard.AfterCardPlayedLate(ctx,whip);Eq(louseTarget.Block,0,"no duplicate after native curl");
        await PowerCmd.Apply<CurlUpPower>(ctx,louseTarget,18,louseTarget,null);
        await guard.BeforeCardPlayed(whip);await HitBug(ValueProp.Move);await HitBug(ValueProp.Move);
        Eq(louseTarget.Block,0,"wait for final hit");
        await guard.AfterCardPlayedLate(ctx,whip);
        Eq(louseTarget.Block,18,"stranded curl");
        Eq(bug.Curled && louseTarget.GetPower<CurlUpPower>()==null?1:0,1,"curl consumed");
        foreach(bool upgraded in new[]{true,false}) foreach(bool bellows in new[]{true,false}){
            var owner=new Player{Wind=bellows?new Bellows():null};
            var tools=new GardenCheck(owner,upgraded);
            for(int combat=0;combat<2;combat++){
                owner.Creature.CombatState=new State();
                for(int turn=1;turn<=2;turn++){
                    owner.Sequence="";
                    owner.PlayerCombatState.TurnNumber=turn;
                    await tools.AfterPlayerTurnStartEarly(ctx,owner);
                    await tools.AfterPlayerTurnStartEarly(ctx,p);
                    await tools.AfterPlayerTurnStartLate(ctx,p);
                    if(turn==1 && bellows)owner.Sequence+="B";
                    await tools.AfterPlayerTurnStartLate(ctx,owner);
                    await tools.AfterPlayerTurnStartEarly(ctx,owner);
                    await tools.AfterPlayerTurnStartLate(ctx,owner);
                    string expected=turn==1 && bellows?"D1BC":turn==1 || upgraded?"D1C":"";
                    Eq(owner.Sequence==expected?1:0,1,"gardening order: "+owner.Sequence);
                    Eq(p.Sequence.Length,0,"ally unaffected");
                }
            }
        }
        Console.WriteLine($"{checks} checks passed");
    }
}
'''
with tempfile.TemporaryDirectory() as folder:
    d=Path(folder)
    loc=root/'assets/localization/zhs'
    labels=json.loads((loc/'card_keywords.json').read_text(encoding='utf-8-sig'))
    assert labels['VIRIDIS_SETTINGS_STREAMER_MODE.description']=='假如你是主播，千万千万千万千万不要关闭该模式，否则可能造成严重后果。'
    (d/'cards.json').write_bytes((loc/'cards.json').read_bytes())
    (d/'Check.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net9.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><OutputType>Exe</OutputType><Nullable>enable</Nullable><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>')
    (d/'Program.cs').write_text(script,encoding='utf-8')
    subprocess.run([os.getenv('STS2_DOTNET','dotnet'),'run','--project',str(d/'Check.csproj')],cwd=d,check=True)
