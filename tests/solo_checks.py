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
enum CardKeyword {Unplayable}
class CardModel { public CardType Type = CardType.Attack; public HashSet<CardKeyword> Keywords=new(); public bool IsUpgraded {get;set;} public State? Pile {get;set;} public ModelId Id=new(1); public bool Owned=true; public void InvokeEnergyCostChanged(){} }
enum ModelVisibility { NotSeen, Visible }
static class ModelDb { public static CardModel[] AllCards = [new(),new(){Id=new(2),Owned=false}]; }
static class CompendiumScope { public static bool IsViridis(CardModel c)=>c.Owned; }
static partial class ViridisSettings {
    public static CompendiumDebugMode CompendiumMode;
    public static HypeRuleMode HypeRuleMode = HypeRuleMode.Full;
    public static bool IsFullHypeMode => HypeRuleMode == HypeRuleMode.Full;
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
    public T CreateCard<T>(Player p) where T:new()=>new T();
    public List<Creature> Enemies=new();
    public List<Creature> HittableEnemies=>Enemies;
    public int TurnNumber=1;
    public State Hand=>this;
    public List<CardModel> Cards=new();
}
class Player {
    public int Gold;
    public Bellows? Wind;
    public T? GetRelic<T>() where T:class=>Wind as T;
    public string Sequence="";
    public State PlayerCombatState=new();
    public Creature Creature;
    public Player(){Creature=new(){Player=this};}
}
class Creature {
    public bool IsEnemy; public int HpLost;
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
static class HypeCounterUI {
    public static (int Sign,string Text) Display;
    public static void Refresh(Player? p) => Display=Status(HypeSystem.KaoziStacks(p),HypeSystem.AntiStompStacks(p),"考子","反踩");
    STATUS_METHOD
}
class RedCoin : CardModel {}
static class LeafCompanion {public static void Dive(Player p){} public static void Refresh(Player p){}}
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
    public static Task Damage(PlayerChoiceContext ctx,Creature c,int n,ValueProp props,Creature dealer){c.HpLost+=n;return Task.CompletedTask;}
    public static Task TriggerAnim(Creature c,string trigger,float delay)=>Task.CompletedTask;
    public static Task GainBlock(Creature c,int n,ValueProp props,CardPlay? play){c.Block+=n;return Task.CompletedTask;}
}
static class Log {public static void Error(string message)=>throw new Exception(message);public static void Info(string message){}}
static class SfxCmd {public static void Play(string sound){}}
static class AttackProps {public static bool IsPoweredAttack(this ValueProp v)=>v==ValueProp.Move;}
class VigorPower : Power {}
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
    public static Task GainGold(decimal gold,Player p){p.Gold+=(int)gold;return Task.CompletedTask;}
    public static int Energy,Ends;
    public static Task GainEnergy(int n,Player p){Energy+=n;return Task.CompletedTask;}
    public static void EndTurn(Player p,bool canBackOut){if(canBackOut)throw new Exception();Ends++;}
}
class Bellows {}
enum PileType {Hand}
static class CardPileCmd {
    public static Task AddGeneratedCardsToCombat(List<CardModel> cards,PileType pile,Player p){
        p.PlayerCombatState.Cards.AddRange(cards);return Task.CompletedTask;
    }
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
    public static bool IsHarvestBlocked(Player p) => false;
    public static Task WitherReadyCards(PlayerChoiceContext ctx, Player p, Field f) => Task.CompletedTask;
    public static Task TriggerPermanents(PlayerChoiceContext ctx,Player p,Field f){
        PermanentTriggers++;return Task.CompletedTask;
    }
    static class ReadyExtraHand {
        public static List<CardModel> Hand=new();
        public static Task Enter(IEnumerable<CardModel> cards){Hand.AddRange(cards);return Task.CompletedTask;}
    }
    public static int ReadyCount=>ReadyExtraHand.Hand.Count;
    READY_HANDLERS
}
static class PowerCmd {
    public static Task Remove(Power p){p.Owner.Powers.Remove(p.GetType());return Task.CompletedTask;}
    public static Task Apply<T>(PlayerChoiceContext ctx, Creature c, decimal n,Creature owner,CardModel? card) where T:Power,new(){
        var x=c.GetPower<T>()??new T{Owner=c};
        x.Amount+=(int)n;c.Powers[typeof(T)]=x;return Task.CompletedTask;
    }
}
class Osty {}
class Wuppy {}
record DamageResult(int TotalDamage,int BlockedDamage,int UnblockedDamage) {
    public int OverkillDamage {get;init;}
    public Creature Receiver {get;init;}=new();
}
'''
for file,name in [('Cards/NewHypeCards.cs','FusionLikeYouPower')]:
    effect=body(file,name)
    script+='class '+name+':Power {\n'+effect[effect.index('public override async Task AfterCardPlayed'):].replace('public override','public')+'\n'
yr=body('Powers/YellowRosePower.cs','FusionYellowRosePower')
script+='enum CardType { Attack, Skill, Power }\n'
script+='class FusionYellowRosePower : Power {\n    public int SkillStacks { get; set; }\n    public int AnyCardStacks { get; set; }\n'+yr[yr.index('public override async Task AfterCardPlayed'):].replace('public override','public')+'\n'
curl=span(source('Hype/HypeCounterPower.cs'),'    // Track real plays','    public override Task AfterSideTurnEnd')
script+='class CurlChecks:Power {\n'+curl.replace('public override','public')+'}\n'
like=body('Cards/NewHypeCards.cs','LikeYou')
assert 'CardType.Power' in like and 'CardKeyword.Exhaust' not in like and 'GainKaozi' not in like
assert 'i < 2' in like and 'CardCmd.Upgrade(joy' not in like and 'Apply<FusionLikeYouPower>' in like
assert 'CardType.Attack' in body('Cards/NewHypeCards.cs','HateYou')
assert 'FromCard<Joy>()' in like and 'KaoziGainVar(1m)' in like
assert 'FusionRootNetwork' in source('Cards/UncommonCards.cs')
assert source('Cultivate/CultivateSystem.cs').count('await NotifyCultivated(ctx, player, target);')==4
landed=body('Cultivate/CultivatePowers.cs','FusionLandedRootPower')
script+='class DexterityPower:Power {} class PlatingPower:Power {} class Tenacity:Power {\n'+landed[landed.index('public override async Task OnCultivated'):].replace('public override','public')+'\n'
script+=r'''
class LikeTest {
    public class Stat { public decimal BaseValue=1m;public void UpgradeValueBy(decimal n)=>BaseValue+=n; }
    Dictionary<string,Stat> DynamicVars=new(){["FusionKaoziPower"]=new()};
    public bool IsUpgraded;
    Task Apply<T>(PlayerChoiceContext c, CardPlay p, Creature target, decimal amount) where T:Power,new()
        => PowerCmd.Apply<T>(c,target,amount,target,null);
'''
script+=span(like,'    protected override async Task OnPlay','        HypeCardPreview.RefreshNow').replace('protected override','public')+'    }\n'
script+=like[like.index('    protected override void OnUpgrade'):].replace('protected override','public')+'\n'
script=script.replace('PileType.Draw, play.Player, CardPilePosition.Random', 'PileType.Hand, play.Player').replace('CardPileCmd.AddGeneratedCardToCombat(','CardPileCmd.AddGeneratedCardToCombatStub(')
script+='static class CardPileCmdExtra { }\n'
script=script.replace('static class CardPileCmd {', 'static class CardPileCmd {\n    public static Task AddGeneratedCardToCombatStub(CardModel card,PileType pile,Player p){p.PlayerCombatState.Cards.Add(card);return Task.CompletedTask;}')
red=body('Cards/ReworkCards1.cs','RedCoin')
assert 'History' not in red and 'RemoveFromDeck' in red and 'CardCmd.Downgrade' in red
script+=r'''
class DamageCmd {
    public static List<List<DamageResult>> ResultsForAttack=new();
    public List<List<DamageResult>> Results=>ResultsForAttack;
    public static DamageCmd Attack(decimal amount)=>new();
    public DamageCmd WithHitCount(int count)=>this;
    public DamageCmd FromCard(object card, CardPlay play)=>this;
    public DamageCmd TargetingAllOpponents(State state)=>this;
    public Task<DamageCmd> Execute(PlayerChoiceContext ctx)=>Task.FromResult(this);
}
class CoinTest {
'''
script+=span(red,'    protected override async Task OnPlay','        if (DeckVersion').replace('protected override','public')+'    }\n}\n'
gold=span(source('Powers/CoinStreamPower.cs'),'    internal static decimal GoldWithinRange','    public override async Task AfterSideTurnEnd')
script=script.replace('class FusionCoinStreamPower : Power {','class FusionCoinStreamPower : Power {\n'+gold.replace('MegaCrit.Sts2.Core.Entities.Players.Player','Player'))

script+=source('Hype/SoloRules.cs').split('namespace Viridis.Hype;')[1]
h=source('Hype/HypeSystem.cs')
script+=span(h,'public static class HypeSystem','    internal static string LeafMood').replace('public static class','static class')
script=script.replace('STATUS_METHOD',span(source('Hype/HypeCounterUI.cs'),'    internal static (int Sign, string Text) Status','    private static string Title'))
script+=h[h.index('    public static void Add('):]
for name in ('AntiStomp','Kaozi'):
    s=source('Hype/'+name+'Power.cs')
    assert 'protected override bool IsVisibleInternal => false;' in s
    script+='class Fusion'+name+'Power:Power{\n'+span(s,'    public override '+('async Task AfterDamageReceived' if name=='AntiStomp' else 'async Task AfterPlayerTurnStart('),'    public override async Task AfterPowerAmountChanged').replace('public override','public')+'}\n'
smug=body('Powers/ReworkPowers.cs','FusionSmugVillagerPower')
script+='class FusionSmugVillagerPower:Power{\n'+span(smug,'public int UpgradedStacks','    public override LocString')
script+=smug[smug.index('private int _lastHarvest'):].replace('public override','public')+'\n'
bud=body('Cards/UncommonCards.cs','FlowerBud')
assert 'new IntVar("BudDamage", 3m)' in bud and 'DynamicVars["BudDamage"].UpgradeValueBy(2m)' in bud
assert 'DynamicVars["BudDamage"].BaseValue' in bud and 'DamageVar(' not in bud
resin=body('Cards/PayoffCards.cs','ResinShell')
for name,var,start,upgrade in [('LeafLitter','Block',9,4),('ResinShell','Damage',20,5)]:
    card=resin if name=='ResinShell' else body('Cards/UncommonCards.cs',name)
    assert f'new {var}Var({start}m,' in card and f'DynamicVars.{var}.UpgradeValueBy({upgrade}m)' in card
    if name=='LeafLitter': assert 'base(2, CardType.Skill' in card
script=script.replace('RESIN_BASE',re.search(r'DamageVar\((\d+)m',resin)[1])
script+='class ResinShell:ResinModel{\n'+resin[resin.index('    protected override async Task OnPlay'):].replace('protected override','public')+'\n'
underworked_src=body('Cards/ReworkCards2.cs','Underworked')
assert 'base(2, CardType.Skill' in underworked_src and 'EndTurn' not in underworked_src
mature=span(source('Cultivate/CultivateSystem.cs'),'    public static Task<int> MatureAll','    private static void InheritHarvestUpgrades')
script=script.replace('READY_HANDLERS',mature.replace('FusionCultivateFieldPower','Field').replace('int maturedCrops = 0;', 'HarvestCalls++;int maturedCrops = 0;'))
script+='class Field:Power{public List<Planting> Pending=new();\n'+span(source('Cultivate/CultivateFieldPower.cs'),'    public override Task BeforeSideTurnEndVeryEarly','\n}').replace('public override','public')+'\n}\n'
avoidance=source('Cultivate/CultivateAvoidance.cs')
assert 'ViridisCultivateDrawer' not in source('Cultivate/CultivatePileUI.cs')
script+=r'''
static class AvoidanceTest {
    enum TargetType { None,AnyEnemy,AllEnemies,RandomEnemy,Self,AnyAlly,AnyPlayer,AllAllies,Osty }
    class Creature(bool enemy=false) {
        public bool IsEnemy=enemy, IsAlive=true, IsHittable=true;
        public bool IsPlayer=>!IsEnemy;
    }
    class Node(Creature entity) {
        public Creature Entity=entity;
        public bool Covered;
        public bool IsInsideTree()=>true;
        public bool IsVisibleInTree()=>true;
    }
    static class GodotObject { public static bool IsInstanceValid(Node node)=>true; }
    class Owner { public Creature Creature=new(), Osty=new(); }
    class CardModel { public Owner Owner=new(); public TargetType TargetType; }
    class Viewport {}
    class NCombatRoom { public static NCombatRoom Instance=new(); public List<Node> CreatureNodes=new(); }
    static class ReadyHandUI { public static bool InCardPlay; public static CardModel? HeldCard; }
    class NPlayerHand { public static NPlayerHand Instance=new(); public bool InCardPlay; }
    static readonly CardModel pressed=new();
    static CardModel HeldCard(NPlayerHand h)=>pressed;
    static Node? hovered;
    static Node? HoveredCreature(Viewport? v)=>hovered;
    static bool CoversTarget(Node n)=>n.Covered;
'''
script+=span(avoidance,'    private static bool ShouldAvoid','    private static CardModel? HeldCard')
script+=span(avoidance,'    private static bool CoversPlayTarget','    private static NCreature? HoveredCreature')
script+=r'''
    public static void Run(Action<int,int,string> eq){
        var enemy=new Node(new(true));
        var self=new Node(pressed.Owner.Creature);
        NCombatRoom.Instance.CreatureNodes.AddRange([self,enemy]);
        pressed.TargetType=TargetType.AnyEnemy;
        ReadyHandUI.HeldCard=pressed;
        var prefs=new ViridisConfigData();
        void Check(bool value,string message)=>eq(ShouldAvoid(null,prefs)?1:0,value?1:0,message);
        foreach(bool a in new[]{false,true}) foreach(bool b in new[]{false,true}){
            prefs.CultivateOverlapOnly=a;
            prefs.CultivatePlayOverlapOnly=b;
            hovered=null;
            enemy.Covered=false;
            ReadyHandUI.InCardPlay=NPlayerHand.Instance.InCardPlay=false;
            Check(false,"no focus");
            hovered=enemy;
            Check(!a,"hover independent");
            enemy.Covered=true;Check(true,"hover covered");
            enemy.Covered=false;
            NPlayerHand.Instance.InCardPlay=true;Check(!b,"normal play independent");
            hovered=null;enemy.Covered=true;Check(true,"press before hover");
            NPlayerHand.Instance.InCardPlay=false;
            ReadyHandUI.InCardPlay=true;Check(true,"ready card press before hover");
            enemy.Covered=false;Check(!b,"ready play independent");
        }
        self.Covered=true;hovered=self;
        Check(false,"self not a target for an enemy card");
        pressed.TargetType=TargetType.Self;Check(true,"covered self");
        pressed.TargetType=TargetType.AllEnemies;enemy.Covered=true;
        Check(true,"covered enemy in area");
        enemy.Entity.IsHittable=false;Check(false,"unhittable enemy");
        enemy.Entity.IsAlive=false;enemy.Entity.IsHittable=true;Check(false,"dead enemy");
        pressed.TargetType=TargetType.None;Check(false,"no target");
    }
}
'''
settings=source('Config/ViridisSettings.cs')
for lang in ('eng','zhs'):
    loc=json.loads((root/'assets/localization'/lang/'card_keywords.json').read_text(encoding='utf-8-sig'))
    assert len([k for k in loc if k.startswith('VIRIDIS_SETTINGS_AVOID_') and loc[k]])==5
script+=span(settings,'public enum CardArtSet','public static class ViridisSettings')
script+='static partial class ViridisSettings {\n'+span(settings,'    public static bool StreamerMode','    public static HypeRuleMode HypeRuleMode')+'}\n'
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
# Exercise the real rarity map, planting countdown and harvest rolls with scripted RNG.
cult=source('Cultivate/CultivateSystem.cs')
assert 'new Planting(src.SourceId, src.TargetRarity, 1, src.Count' not in cult
script+=r'''
static class HarvestPoolTest {
    public enum CardRarity { Basic, Common, Event, Token, Uncommon, Rare, Ancient, Status, Quest, Curse }
    public record Cost(int Canonical,bool CostsX=false);
    public record CardModel(CardRarity Rarity, Cost EnergyCost, bool CanBeGeneratedInCombat=true);
    class Player {
        public Player RunState=>this;
        public Player Rng=>this;
        public Player CombatCardSelection=>this;
        public Queue<int> Rolls=new();
        public List<int> Bounds=new();
        public int NextInt(int bound) {
            Bounds.Add(bound);
            int v=Rolls.Dequeue();
            return v<bound ? v : throw new Exception("out-of-range harvest roll");
        }
    }
    static List<CardModel> cards=new();
    static IEnumerable<CardModel> Pool(bool statusOnly)=>cards.Where(c=>(c.Rarity==CardRarity.Status)==statusOnly);
'''
script+=span(cult,'    public static int XOf','    private sealed class HandCultivateBatch')
script+=span(cult,'    private static CardModel? Pick(', '\n}\n\npublic sealed class Planting')
script+='\n'+cult[cult.index('public sealed class Planting'):]
script+=r'''
    public static void Run(Action<int,int,string> eq) {
        var p=new Player();
        var rare=CardRarity.Rare;
        var ancient=CardRarity.Ancient;
        foreach(var (r,t) in new[]{
            (CardRarity.Status,CardRarity.Common),(CardRarity.Quest,CardRarity.Common),
            (CardRarity.Basic,CardRarity.Uncommon),(CardRarity.Common,CardRarity.Uncommon),
            (CardRarity.Token,CardRarity.Uncommon),(CardRarity.Event,CardRarity.Uncommon),
            (CardRarity.Uncommon,rare),(rare,ancient),(CardRarity.Curse,CardRarity.Status)}) {
            cards=[new(t,new(1)),new(t,new(0))];
            if(t!=ancient)cards.Insert(0,new(t,new(0,true)));
            var seed=new Planting(new ModelId(1),TargetRarity(r),XOf(new(r,new(0))),1,r);
            eq(seed.TurnsLeft,1,"zero cost countdown");
            p.Rolls.Enqueue(0);
            var result=Pick(p,seed.TargetRarity,seed.X,r==CardRarity.Curse);
            eq(ReferenceEquals(result,cards.Last())?1:0,1,"zero cost chain "+r);
            eq(p.Bounds.Last(),1,"exact pool, no extra X roll");
        }
        eq(XOf(new(rare,new(0,true))),1,"X material");
        eq(XOf(new(rare,new(-1))),1,"no energy cost");
        eq(XOf(new(rare,new(4))),3,"cost ceiling");
        cards=[new(rare,new(0)),new(rare,new(1)),new(rare,new(0,true))];
        p.Rolls.Enqueue(0);
        eq(Pick(p,rare,3,false)!.EnergyCost.Canonical,1,"lower fixed fallback");
        cards=[new(ancient,new(4)),new(ancient,new(0,true),false)];
        int[] counts=[5,7,5,5];
        foreach(int cost in new[]{0,1,2,3})
            for(int i=0;i<counts[cost];i++)cards.Add(new(ancient,new(cost)));
        int firstX=cards.Count;
        for(int n=1;n<=2;n++) {
            cards.Add(new(ancient,new(0,true)));
            for(int cost=0;cost<=3;cost++) {
                int[] hits=new int[n];
                for(int ticket=0;ticket<2*counts.Sum()+n;ticket++) {
                    p.Bounds.Clear();
                    p.Rolls.Enqueue(ticket);
                    if(ticket>=n)p.Rolls.Enqueue(0);
                    var result=Pick(p,ancient,cost,false)!;
                    if(p.Bounds[0]!=2*counts.Sum()+n || p.Rolls.Count!=0)throw new Exception("ancient denominator or RNG");
                    if(result.EnergyCost.CostsX)hits[cards.FindIndex(c=>ReferenceEquals(c,result))-firstX]++;
                    else if(result.EnergyCost.Canonical!=cost || p.Bounds.Last()!=counts[cost])
                        throw new Exception("incorrect fixed cost pool");
                }
                foreach(int hitsPerCard in hits)eq(hitsPerCard,1,"half weight per X ancient");
            }
        }
    }
}
'''
# Run the actual selection and upgrade methods against two piles and a scripted combat RNG.
network=source('Cultivate/MycorrhizalNetworkPower.cs')
newCard=body('Cards/MycorrhizalNetwork.cs','MycorrhizalNetwork')
assert 'base(3, CardType.Power, CardRarity.Rare' in newCard
assert 'PowerVar<FusionMycorrhizalNetworkPower>(2m)' in newCard and 'UpgradeValueBy(1m)' in newCard
assert 'AfterPlayerTurnStartLate' in network and 'Owner.Player != player' in network
script+=r'''
static class NetworkTests {
    public enum CardRarity { Basic, Common, Event, Token, Uncommon, Rare, Ancient, Status, Quest, Curse }
    enum CardPreviewStyle { None }
    public class Player {
        public Player RunState=>this;
        public Player Rng=>this;
        public Player CombatCardSelection=>this;
        public Queue<int> rolls=new();
        public int NextInt(int count){
            int n=rolls.Dequeue();
            return n<count?n:throw new Exception("invalid network choice");
        }
    }
    public class CardModel(int max=1,bool seed=false) {
        public Player? Owner;
        public int CurrentUpgradeLevel;
        public int MaxUpgradeLevel=>max;
        public bool IsUpgraded=>CurrentUpgradeLevel>0;
        public bool IsUpgradable=>CurrentUpgradeLevel<max;
        public string Title=>"card+"+CurrentUpgradeLevel;
        public CardRarity Rarity=>seed ? CurrentUpgradeLevel switch{
            0=>CardRarity.Basic,1=>CardRarity.Uncommon,_=>CardRarity.Rare}:CardRarity.Common;
        public CardModel ToMutable()=>new(max,seed);
        public void UpgradeInternal(bool silent){
            if(!IsUpgradable)throw new Exception("maxed card upgraded");
            CurrentUpgradeLevel++;
        }
        public void FinalizeUpgradeInternal(){}
    }
    class CultivateCard():CardModel(999) {
        public int PermanentBlockValue=>10+4*CurrentUpgradeLevel;
        public int PermanentDamageValue=>PermanentBlockValue;
    }
    static class CardCmd {
        public static void Upgrade(CardModel c,CardPreviewStyle style)=>c.UpgradeInternal(false);
    }
    static class ModelDb {
        public static readonly CardModel[] Cards=[new(),new(2,true),new(0)];
        public static CardModel? GetByIdOrNull<T>(ModelId id)=>Cards.ElementAtOrDefault(id.Number);
    }
    static class CultivateSystem {
'''
script+=span(cult,'    public static CardRarity? TargetRarity','    private sealed class HandCultivateBatch')+'}\n'
script+=cult[cult.index('public sealed class Planting'):]
script+=network[network.index('    internal static int UpgradeRandom'):].rsplit('}',1)[0]
script+=r'''
    public static void Run(Action<int,int,string> eq){
        var p=new Player();
        Planting Crop(int id)=>new(new ModelId(id),CardRarity.Uncommon,2,1,id==1?CardRarity.Basic:CardRarity.Common);
        var seed=Crop(1);var plain=Crop(0);var blocked=Crop(2);var missing=Crop(99);
        var ready=Crop(0);var actual=new CardModel();ready.ReadyCard=actual;ready.IsReady=true;
        var pine=Crop(0);pine.Permanent=true;pine.Card=new CultivateCard();
        var done=Crop(0);done.IsReady=true;done.ReadyCard=new CardModel(){CurrentUpgradeLevel=1};
        Planting[] list=[blocked,done,missing,seed,plain,ready,pine];
        p.rolls.Enqueue(2);p.rolls.Enqueue(0);
        eq(UpgradeRandom(p,list,2),2,"base selects two");
        eq(actual.CurrentUpgradeLevel,1,"actual ready card upgraded");
        eq(seed.UpgradeLevel,1,"growing seed upgraded");
        eq((int)seed.TargetRarity!,(int)CardRarity.Rare,"seed rarity step");
        eq(seed.TurnsLeft,2,"countdown preserved");
        eq(plain.UpgradeLevel+blocked.UpgradeLevel+pine.UpgradeLevel,0,"no unrelated changes");
        eq(UpgradeRandom(p,list,3),3,"upgraded capacity");
        eq(pine.UpgradeLevel,1,"permanent upgrade");
        eq((int)(pine.StoredDamage+pine.StoredBlock),28,"permanent preview");
        eq((int)seed.TargetRarity!,(int)CardRarity.Ancient,"seed+2 target");
        eq(seed.UpgradeLevel,2,"seed+2 inheritance");
        eq(plain.Upgraded?1:0,1,"ordinary harvest upgrade");
        eq(ModelDb.Cards[1].CurrentUpgradeLevel,0,"canonical untouched");
        eq(UpgradeRandom(p,list,5),1,"limited candidates, no repeats");
        eq(pine.UpgradeLevel,2,"multi-upgrade once per trigger");
        eq(UpgradeRandom(p,[blocked,done,missing],3),0,"nothing eligible");
        eq(UpgradeRandom(p,[],2),0,"empty field");
    }
}
'''
# Exercise per-play resource sharing, turn resets and the dealer/target checks.
poppy=body('Powers/BluePoppyPower.cs','FusionBluePoppyPower')
redwood=body('Powers/DawnRedwoodPower.cs','FusionDawnRedwoodPower')
demote=body('Cards/ReworkCards2.cs','PermanentDemotion')
assert 'PermanentDemotion' in demote
assert cult.count('await Wither(ctx, player, planting);')>=2
assert 'GymnospermKeyword.Value' in body('Cards/AncientCards6.cs','DawnRedwood')
assert 'CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None' in source('Cultivate/GymnospermKeyword.cs')
for lang, label in [('zhs','裸子植物'),('eng','Gymnosperm')]:
    folder=root/'assets/localization'/lang
    cards=json.loads((folder/'cards.json').read_text(encoding='utf-8-sig'))
    assert all(not text.endswith(('[gold]'+label+'[/gold]。','[gold]'+label+'[/gold].')) for text in cards.values())
    assert label in cards['VIRIDIS_CARD_FUSION_TRUE_GYMNOSPERM.description']

script+=r'''
static class AncientResourceTests {
    enum CombatSide { Player, Enemy }
    class PlayerChoiceContext {}
    class ICombatState {}
    class Player {}
    class NoEnergyGainPower {}
    class StrengthPower {}
    class Creature(Player player,bool enemy=false) {
        public Player Player=player;
        public bool IsEnemy=enemy, Locked;
        public int Strength;
        public NoEnergyGainPower? GetPower<T>()=>Locked?new():null;
    }
    record DamageResult(int UnblockedDamage);
    static class PowerCmd {
        public static Task Apply<T>(PlayerChoiceContext ctx,Creature target,int n,Creature source,CardModel? card){
            target.Strength+=n;return Task.CompletedTask;
        }
    }
    class AbstractModel {}
    class CardModel(Player player):AbstractModel {
        public Player Owner=player;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public decimal Gain(FusionBluePoppyPower p)=>p.ModifyEnergyGain(Owner,2);
    }
    class CultivateCard(Player p):CardModel(p) {}
    record CardPlay(CardModel Card) { public Player Player=>Card.Owner; }
    class FusionDawnRedwoodPower(Creature Owner) {
        int Amount=3;
        void Flash(){}
'''
script+=redwood[redwood.index('    public override async Task AfterDamageGiven'):].replace('public override','public')
script+=r'''
    class FusionBluePoppyPower(Creature Owner):AbstractModel {
        public int Amount=1;
        private Data data=new();
        Data GetInternalData<T>()=>data;
        void Flash(){}
'''
script+=poppy[poppy.index('    private sealed class Data'):].replace('protected override','private').replace('public override','public').replace('new StackTrace','new System.Diagnostics.StackTrace').replace('props.IsCardOrMonsterMove()','props.HasFlag(ValueProp.Move)')
script+=r'''
    public static async Task Run(Action<int,int,string> eq) {
        Player player=new(); Creature owner=new(player), foe=new(new(),true);
        var power=new FusionBluePoppyPower(owner);
        CardModel card=new(player); CardPlay a=new(card), b=new(card), c=new(card);
        int Block(CardPlay? play)=> (int)power.ModifyBlockMultiplicative(owner,5,ValueProp.Move,card,play);
        eq(Block(null),2,"preview");
        eq((int)power.CardEnergy(a,2),4,"energy consumes one play");
        eq(Block(a),2,"block after energy");
        await power.AfterModifyingBlockAmount(10,card,a);
        eq(Block(a),2,"repeated block");
        eq(Block(b),1,"replay distinct");
        eq((int)power.CardEnergy(b,1),1,"spent");
        power.Amount++;
        eq(Block(b),2,"stack");
        await power.AfterModifyingBlockAmount(10,card,b);
        eq((int)power.CardEnergy(b,2),4,"energy after block");
        eq(Block(c),1,"stack exhausted");
        await power.BeforeSideTurnStart(new(),CombatSide.Enemy,[foe],new());
        eq(Block(c),1,"enemy turn");
        await power.BeforeSideTurnStart(new(),CombatSide.Player,[owner],new());
        power.Amount=1;
        owner.Locked=true;
        eq((int)power.CardEnergy(a,1),1,"no energy gain");
        owner.Locked=false;
        await power.AfterModifyingBlockAmount(0,card,a);
        eq((int)power.CardEnergy(new(new CardModel(foe.Player)),2),2,"other player");
        eq((int)power.ModifyEnergyGain(player,2),2,"non-card energy");
        await power.BeforeCardPlayed(c);
        eq((int)power.ModifyEnergyGain(player,2),2,"incidental gain");
        eq((int)card.Gain(power),4,"direct native card gain");
        await power.AfterCardPlayed(new(),c);
        eq(Block(a),1,"native consumes one play");
        var tree=new FusionDawnRedwoodPower(owner);
        Task Hit(Creature dealer,Creature target,int n)=>tree.AfterDamageGiven(new(),dealer,new(n),ValueProp.Move,target,card);
        await Hit(owner,foe,0);await Hit(foe,foe,10);await Hit(owner,owner,1);
        eq(owner.Strength,0,"blocked, other dealer or self");
        await Hit(owner,foe,1);await Hit(owner,foe,50);
        eq(owner.Strength,6,"per unblocked hit");
    }
}
'''

# Exercise the production pine resolution, harvest inheritance and end-of-turn refresh.
pine=body('Cards/AncientCards.cs','SmallPine')
assert 'BlockVar(7m' in pine and 'DamageVar(7m' in pine and 'MaxUpgradeLevel => 999_999_999' in pine
assert 'ResolveAndUpgrade(ctx, play.Player, play)' in pine and 'PermanentCultivateKeyword.Value' in pine
assert 'InheritHarvestUpgrades(card, Math.Max(1, p.UpgradeLevel))' in cult
assert 'InheritHarvestUpgrades(clone, readyCard.CurrentUpgradeLevel)' in cult
assert 'target.ClonePreservingMutability()' in cult and 'src.Card?.ClonePreservingMutability()' in cult
script+=r'''
static class PineTests {
    record CardPlay(Player Player, CardModel Card);
    enum CardPreviewStyle { None }
    class CardModel {
        public int CurrentUpgradeLevel;
        public bool IsUpgraded=>CurrentUpgradeLevel>0;
        public int MaxUpgradeLevel=1;
        public virtual void OnUpgrade(){}
    }
    static class CardCmd {
        public static void Upgrade(CardModel card,CardPreviewStyle style) {
            if(card.CurrentUpgradeLevel>=card.MaxUpgradeLevel)throw new Exception("upgrade overflow");
            card.CurrentUpgradeLevel++;
            card.OnUpgrade();
        }
    }
    class Planting {
        public CardModel? Card;
        public int UpgradeLevel;
        public bool Upgraded;
        public string Title="";
        public decimal StoredBlock,StoredDamage;
    }
    static string PlantingTitle(CardModel card)=>$"pine+{card.CurrentUpgradeLevel}";
    static class BlockProps {public const ValueProp card=ValueProp.Move;}
    static class CreatureCmd {
        public static Task GainBlock(Creature c,decimal n,ValueProp v,CardPlay? play){
            c.Block+=(int)n;return Task.CompletedTask;
        }
    }
    class DamageCmd(decimal n) {
        public static int Damage;
        public static DamageCmd Attack(decimal n)=>new(n);
        public DamageCmd FromCard(CardModel c,CardPlay? play)=>this;
        public DamageCmd TargetingRandomOpponents(State state)=>this;
        public DamageCmd WithHitFx(string path)=>this;
        public Task Execute(PlayerChoiceContext ctx){Damage+=(int)n;return Task.CompletedTask;}
    }
    class Var {
        public decimal BaseValue=7;
        public void UpgradeValueBy(decimal n)=>BaseValue+=n;
    }
    class SmallPine:CardModel {
        public SmallPine(){MaxUpgradeLevel=999999999;}
        public SmallPine DynamicVars=>this;
        public Var Block=new(),Damage=new();
        public decimal PermanentBlockValue=>Block.BaseValue;
        public decimal PermanentDamageValue=>Damage.BaseValue;
'''
script+=pine[pine.index('    internal async Task ResolveAndUpgrade'):].replace('protected override','public override')
script+=span(cult,'    private static async Task TriggerPermanent(','    private static async Task<FusionCultivateFieldPower?> GetOrApply')
script+=span(cult,'    private static void InheritHarvestUpgrades','    private static CardModel? CreateReadyCard').replace('MegaCrit.Sts2.Core.Nodes.CommonUi.','')
script+=r'''
    public static async Task Run(Action<int,int,string> eq) {
        var p=new Player();var ctx=new PlayerChoiceContext();
        p.Creature.CombatState=new State{Enemies=[new Creature()]};
        var card=new SmallPine();var play=new CardPlay(p,card);
        await card.ResolveAndUpgrade(ctx,p,play);
        eq(p.Creature.Block,7,"base pine block");eq(DamageCmd.Damage,7,"base pine attack");
        var crop=new Planting{Card=card};
        int total=7;
        foreach(int value in new[]{11,16,22,29,37}) {
            total+=value;await TriggerPermanent(ctx,p,crop);
            eq(p.Creature.Block,total,"permanent block");eq(DamageCmd.Damage,total,"permanent hit");
            eq((int)crop.StoredBlock,(int)card.Block.BaseValue,"pine preview");
            eq(crop.UpgradeLevel,card.CurrentUpgradeLevel,"pine title level");
        }
        var seed=new SmallPine();InheritHarvestUpgrades(seed,2);
        eq((int)seed.Damage.BaseValue,16,"seed+2 inherited damage");
        eq((int)seed.Block.BaseValue,16,"seed+2 inherited block");
        var copy=new SmallPine();InheritHarvestUpgrades(copy,seed.CurrentUpgradeLevel);
        await TriggerPermanent(ctx,p,new Planting{Card=copy});
        eq((int)seed.Damage.BaseValue,16,"separate plant");
        eq((int)copy.Damage.BaseValue,22,"copied plant growth");
        var ordinary=new CardModel();InheritHarvestUpgrades(ordinary,2);
        eq(ordinary.CurrentUpgradeLevel,1,"ordinary harvest cap");
    }
}
'''
# New ancient cards: run actual effects against deterministic piles and turn history.
plane=body('Cards/ImportedCards.cs','LondonPlane')
mahonia,rose,azalea=[body('Cards/AncientCards5.cs',n) for n in
    ('Mahonia','LittleGirlRose','AlpineRhododendron')]
assert 'UncommonBonus' in plane and 'CommonBonus' in plane and 'base(1, CardType.Power, CardRarity.Ancient' in plane
assert 'Draw(ctx, 2m, play.Player)' in body('Cards/AncientCards2.cs','MicaPhilodendron')
yellow=body('Cards/AncientCards2.cs','YellowRose')
assert 'PowerVar<FusionYellowRosePower>(1m)' in yellow and 'base(2, CardType.Power' in yellow
assert 'PowerVar<FusionMahoniaPower>(2m)' in mahonia and 'UpgradeValueBy(1m)' in mahonia
assert 'DamageVar(10m' in rose and 'Damage.UpgradeValueBy(3m)' in rose
assert all('HasEnergyCostX => true' in c for c in (rose,azalea))
# Verify the eight revised Ancients, including the gymnosperm tags used by True Gymnosperm.
apple,willow,primrose,bitter=[body('Cards/AncientCards2.cs',n) for n in
    ('Apple','CushionWillow','EveningPrimrose','Bittercress')]
cedar=body('Cards/AncientCards3.cs','Cedar')
fern=body('Cards/AncientCards4.cs','LongLeafFern')
mulberry=body('Cards/AncientCards4.cs','Mulberry')
assert 'GymnospermKeyword.Value' not in body('Cards/AncientCards.cs','SmallPine')
for file,names in [(3,['Cedar','Ginkgo']),(4,['Yew']),(6,['DawnRedwood'])]:
    for name in names:
        assert 'Append(GymnospermKeyword.Value)' in body(f'Cards/AncientCards{file}.cs',name)
for name in ('BrackenFern','LongLeafFern'):
    b = body('Cards/AncientCards4.cs',name)
    assert 'Append(FernKeyword.Value)' in b
    assert 'GymnospermKeyword.Value' not in b
assert 'FernKeyword.Value' not in body('Cards/NewCards2.cs','TrueGymnosperm')
assert 'base(0, CardType.Skill' in willow
assert 'BlockVar(14m' in apple and 'DamageVar(14m' in apple and apple.count('UpgradeValueBy(5m)')==2
assert 'new IntVar("Draw", 1m)' in bitter and '["Draw"].UpgradeValueBy(1m)' in bitter
assert 'DamageVar(12m' in bitter and 'Damage.UpgradeValueBy(4m)' in bitter
assert 'CardKeyword.Exhaust, CardKeyword.Ethereal' in primrose and 'Retain' not in primrose
assert 'PowerVar<VulnerablePower>(2m)' in primrose and '["VulnerablePower"].UpgradeValueBy(2m)' in primrose
assert primrose.index('await Apply<VulnerablePower>') < primrose.index('await Hit(') and '.Sum(intent =>' in primrose
assert 'CardType.Skill, CardRarity.Ancient, TargetType.Self' in fern and 'Damage' not in fern
assert 'BlockVar(11m' in fern and 'Block.UpgradeValueBy(4m)' in fern and fern.count('CreateClone()')==2
assert 'discardCopy, PileType.Discard' in fern and 'drawCopy, PileType.Draw' in fern
assert 'PowerVar<BlurPower>(1m)' in cedar and 'await Apply<BlurPower>' in cedar
assert 'BlockVar(20m' in cedar and 'Block.UpgradeValueBy(5m)' in cedar
assert 'PowerVar<FusionCedarPower>(7m)' in cedar and '["FusionCedarPower"].UpgradeValueBy(3m)' in cedar
assert 'PowerVar<FusionMangoPower>(45m)' in mulberry and '["FusionMangoPower"].UpgradeValueBy(10m)' in mulberry
assert 'PowerVar<VulnerablePower>(2m)' in mulberry and '["VulnerablePower"].UpgradeValueBy(1m)' in mulberry
assert 'AddKeyword(CardKeyword.Retain)' in azalea and 'IsUpgraded' not in azalea
for lang in ('zhs','eng'):
    table=json.loads((root/f'assets/localization/{lang}/cards.json').read_text(encoding='utf-8-sig'))
    for name in ('LONG_LEAF_FERN','CEDAR','MULBERRY','EVENING_PRIMROSE','ALPINE_RHODODENDRON','BITTERCRESS','APPLE','CUSHION_WILLOW'):
        key='VIRIDIS_CARD_FUSION_'+name
        desc=table[key+'.description']
        assert desc==table[key+'.smartDescription']
        if name=='ALPINE_RHODODENDRON': assert 'X!' in desc and 'X+1' not in desc
        if name=='LONG_LEAF_FERN': assert '{Block:diff()}' in desc and 'Damage' not in desc
        if name=='CEDAR': assert '{BlurPower:diff()}' in desc
for name,file,method in [('Cedar','NewPowers2','AfterDamageReceived'),('Mango','AncientPowers3','AfterSideTurnEnd')]:
    code=body('Powers/'+file+'.cs','Fusion'+name+'Power')
    script+='class '+name+'Test:Power { public int AmountOnTurnStart {get;set;}\n'+code[code.index('    public override async Task '+method):].replace('public override','public')+'\n'
script+=r'''
static class AncientTimingTest {
    public static async Task Run(Action<int,int,string> eq){
        var ctx=new PlayerChoiceContext();var self=new Creature{CombatState=new()};
        var a=new Creature{IsEnemy=true};var b=new Creature{IsEnemy=true};
        self.CombatState.Enemies.AddRange([a,b]);
        var guard=new CedarTest{Owner=self,Amount=7};
        await guard.AfterDamageReceived(ctx,self,new(5,5,0),ValueProp.Move,a,null);
        eq(self.Block,7,"cedar fully blocked");
        await guard.AfterDamageReceived(ctx,self,new(8,0,8),ValueProp.Move,b,null);
        eq(self.Block,14,"cedar next hit");
        guard.Amount=10;
        await guard.AfterDamageReceived(ctx,self,new(2,0,2),ValueProp.Move,a,null);
        await guard.AfterDamageReceived(ctx,self,new(2,0,2),ValueProp.Unpowered,b,null);
        await guard.AfterDamageReceived(ctx,self,new(2,0,2),ValueProp.Move,self,null);
        await guard.AfterDamageReceived(ctx,b,new(2,0,2),ValueProp.Move,a,null);
        eq(self.Block,24,"cedar only incoming attacks");
        var delayed=new MangoTest{Owner=self,Amount=45};
        self.Powers[typeof(MangoTest)]=delayed;
        await delayed.AfterSideTurnEnd(ctx,CombatSide.Player,[self]);
        eq(a.HpLost,0,"no early mulberry damage");
        delayed.AmountOnTurnStart=45;delayed.Amount+=55;
        await delayed.AfterSideTurnEnd(ctx,CombatSide.Enemy,[a,b]);
        eq(a.HpLost,0,"no enemy turn damage");
        await delayed.AfterSideTurnEnd(ctx,CombatSide.Player,[self]);
        eq(a.HpLost,45,"first delayed wave");eq(b.HpLost,45,"all enemies");
        eq(delayed.Amount,55,"separate later cast");
        delayed.AmountOnTurnStart=55;
        await delayed.AfterSideTurnEnd(ctx,CombatSide.Player,[self]);
        eq(b.HpLost,100,"second delayed wave");eq(self.Powers.Count,0,"remove on completion");
    }
}
'''
script+=r'''
static class AncientEffectsTest {
    enum CardType { Attack,Skill,Power,Status }
    enum CardRarity { Basic,Common,Ancient,Rare }
    enum PowerType { Buff,Debuff }
    class CardModel {
        public CardRarity Rarity=CardRarity.Ancient;
        public int BaseReplayCount;
        public CardType Type;
    }
    record Plant(bool IsReady, CardModel? ReadyCard);
    class FusionCultivateFieldPower { public List<Plant> Pending=new(); }
    record CardPlay(Player Player,CardModel Card);
    class Player {
        public Player Creature=>this;
        public Player PlayerCombatState=>this;
        public Player PlayerSelf=>this;
        public IEnumerable<CardModel> AllCards=[];
        public FusionCultivateFieldPower Field=new();
        public FusionCultivateFieldPower GetPower<T>()=>Field;
        public int? CombatState=1;
        public List<Power> Powers=new();
        public int Strength,Dexterity;
    }
    record Power(Player Owner, PowerType Type);
    class StrengthPower {}
    class DexterityPower {}
    class PlayerChoiceContext {}
    static class PowerCmd {
        public static Task Remove(Power p){p.Owner.Powers.Remove(p);return Task.CompletedTask;}
        public static Task Apply<T>(PlayerChoiceContext ctx,Player p,int amount,Player owner,CardModel card) {
            if(typeof(T)==typeof(StrengthPower))p.Strength+=amount;
            if(typeof(T)==typeof(DexterityPower))p.Dexterity+=amount;
            return Task.CompletedTask;
        }
    }
    record CardPlayFinishedEntry(int Turn,CardPlay CardPlay) {
        public bool HappenedThisTurn(int turn)=>turn==Turn;
    }
    class CombatManager {
        public static CombatManager Instance=new();
        public CombatManager History=>this;
        public List<CardPlayFinishedEntry> CardPlaysFinished=new();
    }
    class TestPower(Player Owner) {
        public int Amount=2;
        readonly Data dataStore=new();
        Data GetInternalData<T>()=>dataStore;
'''
power=source('Powers/MahoniaPower.cs')
script+=power[power.index('    private sealed class Data'):].replace('protected override object','private object').replace('public override async','public async').replace('Owner.Player','Owner.PlayerSelf')
script+=r'''
    class Effects:CardModel {
        public int X, Hits, Refund;
        public bool IsUpgraded;
        public Effects DynamicVars=>this;
        public Effects BlockValue=>this;
        public Effects Damage=>this;
        public int BaseValue=>10;
        int ResolveEnergyXValue()=>X;
        object ResolveEnemy(CardPlay play)=>play;
        Task Block(PlayerChoiceContext ctx,CardPlay play,int amount)=>Task.CompletedTask;
        Task Hit(PlayerChoiceContext ctx,CardPlay play,object target,int amount,int times){Hits+=times;return Task.CompletedTask;}
        Task Energy(PlayerChoiceContext ctx,CardPlay play,int amount){Refund+=amount;return Task.CompletedTask;}
'''
for card,n in [(rose,'Rose')]:
    script+=card[card.index('    protected override async Task OnPlay'):].split('    protected override void OnUpgrade')[0].split('\n}')[0].replace('protected override async Task OnPlay','public async Task '+n).replace('DynamicVars.Block.','DynamicVars.BlockValue.')
script+=span(azalea,'    private const int DamageLimit','    public override decimal ModifyDamageCap')
script+=r'''
    }
    public static async Task Run(Action<int,int,string> eq) {
        var ctx=new PlayerChoiceContext();var p=new Player();var ally=new Player();
        var c=new Effects();var play=new CardPlay(p,c);
        await c.Rose(ctx,play);eq(c.Hits+c.Refund,0,"zero X");
        c.X=1;await c.Rose(ctx,play);eq(c.Hits,1,"one X hit");eq(c.Refund,0,"one X refunds zero");
        c.Hits=0;c.X=4;await c.Rose(ctx,play);eq(c.Hits,4,"rose hits");eq(c.Refund,3,"rose refund X-1");
        int[] expected=[1,1,2,6,24,120,720,5040,40320,362880,3628800,39916800,479001600,999999999];
        for(int i=0;i<expected.Length;i++)
            eq(Effects.FactorialDamage(i),expected[i],"factorial");
        eq(Effects.FactorialDamage(int.MaxValue),999999999,"factorial overflow");
        var power=new TestPower(p);
        async Task Finish(Player who,CardType type,bool active=true){
            var card=new CardPlay(who,new(){Type=type});
            CombatManager.Instance.CardPlaysFinished.Add(new(p.CombatState!.Value,card));
            if(active)await power.AfterCardPlayed(ctx,card);
        }
        p.Powers=[new(p,PowerType.Debuff),new(p,PowerType.Buff),new(p,PowerType.Debuff)];
        await Finish(p,CardType.Attack,false);await Finish(p,CardType.Skill,false);
        await Finish(p,CardType.Power);
        eq(p.Strength,2,"power last");eq(p.Dexterity,2,"both stats");eq(p.Powers.Count,1,"cleanse");
        await Finish(p,CardType.Power);eq(p.Strength,2,"once per turn");
        p.CombatState++;power.Amount=3;
        await Finish(p,CardType.Power);await Finish(ally,CardType.Skill);await Finish(p,CardType.Attack);
        await Finish(p,CardType.Status);eq(p.Strength,2,"owner and type filters");
        await Finish(p,CardType.Skill);eq(p.Strength,5,"new turn");eq(p.Dexterity,5,"upgraded gain");
    }
}
'''
# Run the production card filters with isolated data (CultivationMastery kept at 0.7.2-balance).
mastery=body('Cards/FarmingCards.cs','CultivationMastery')
assert 'CultivationMastery' in mastery
taste=body('Cards/TasteCards.cs','NicheTaste')
division=body('Cards/UncommonCards.cs','Division')
photo=body('Cards/CommonCards2.cs','Photosynthesis')
assert 'CardRarity.Common' in division and 'new IntVar("Copies", 1m)' in division
assert 'DynamicVars["Copies"].UpgradeValueBy(1m)' in division and 'CultivateWithCopies' in division
assert 'CardRarity.Uncommon' in photo and 'CanonicalKeywords => [CardKeyword.Exhaust]' in photo
assert 'RemoveKeyword(CardKeyword.Exhaust)' in photo and 'new EnergyVar(1), new CardsVar(1)' in photo
assert 'ShouldExhaust(c.Rarity, IsUpgraded)' in taste and taste.count('CardCmd.Upgrade(')==2
script+=r'''
static class CropCardTests {
    internal enum CardRarity { Basic, Common, Uncommon, Rare, Ancient, Status, Curse }
'''
script+=span(taste,'    internal static bool ShouldExhaust','    protected override async Task OnPlay')
script+=r'''
    static int count,energy,drawn;
    static int Pile(CardPlay p)=>count;
    static (int IntValue,int BaseValue) EnergyVar=>(1,1);
    static ((int IntValue,int BaseValue) Energy,(int IntValue,int BaseValue) Cards) DynamicVars=>(EnergyVar,EnergyVar);
    static Task Energy(PlayerChoiceContext c,CardPlay play,int n){energy+=n;return Task.CompletedTask;}
    static class CardPileCmd {
        public static Task Draw(PlayerChoiceContext c,int n,global::Player p){drawn+=n;return Task.CompletedTask;}
    }
'''
script+=span(photo,'    protected override async Task OnPlay','    protected override void OnUpgrade').replace('protected override','static')
script+=r'''
    public static async Task Run(Action<int,int,string> eq) {
        foreach(bool upgraded in new[]{false,true})
            foreach(var r in Enum.GetValues<CardRarity>()){
                bool expected=r switch { CardRarity.Rare or CardRarity.Ancient=>false,CardRarity.Uncommon=>upgraded,_=>true };
                eq(ShouldExhaust(r,upgraded)?1:0,expected?1:0,"taste "+r);
            }
        foreach(int n in new[]{0,1,6}){
            count=n;energy=drawn=0;
            await OnPlay(new(),new(new global::Player()));
            eq(energy,n,"photosynthesis energy");eq(drawn,n,"photosynthesis draws");
        }
    }
}
'''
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
# Exercise the production pile transitions with a deterministic card movement double.
adapter=source('Cultivate/ReadyExtraHand.cs')
script+=r'''
static class ReadyTest {
    enum PileType {Ready, Hand, Discard, Other}
    class CardPile(PileType type) {
        public readonly PileType Type=type;
        public List<CardModel> Cards=new();
    }
    class CardModel {
        public CardPile? Pile=new(PileType.Ready);
        public string Id=>"test";
    }
    class Player {
        public Player Creature=>this;
        public Player CombatState=>this;
        public bool ContainsCard(CardModel card)=>true;
        public Player PlayerCombatState=>this;
        public CardPile Hand=new(PileType.Hand);
    }
    class Planting(CardModel card) {public bool IsReady=true;public CardModel ReadyCard=card;}
    class FusionCultivateFieldPower {public List<Planting> Pending=new();}
    static class Log {public static void Warn(string s){} public static void Error(string s){} }
    static class CardPileCmd {
        public static int moves,fail;
        public static Task Add(CardModel card,PileType dest){
            moves++;
            if(fail==1)return Task.CompletedTask;
            if(fail==2)throw new Exception();
            card.Pile=new(dest);
            if(fail==3)throw new Exception();
            return Task.CompletedTask;
        }
        public static Task AddGeneratedCardToCombat(CardModel card,PileType dest,Player player)=>Add(card,dest);
    }
    static PileType? _type=PileType.Ready;
'''
script+=span(adapter,'    internal static bool Contains','    internal static async Task Enter').replace('internal static','private static')
script+=span(adapter,'    internal static async Task<bool> TryMove','    internal static Task<(int, int)> Spend').replace('internal static','private static')
script+=span(adapter,'        private static void Postfix','\n    }\n}')
script+=r'''
    public static async Task Run(Action<int,int,string> eq) {
        var player=new Player();
        foreach(var dest in new[]{PileType.Hand,PileType.Discard})
        foreach(int mode in new[]{0,1,2,3}){
            CardPileCmd.fail=mode;
            var card=new CardModel();var entry=new Planting(card);
            var field=new FusionCultivateFieldPower{Pending=[new(new()),entry,new(new())]};
            bool success=mode==0||mode==3;
            eq(await TryMove(player,field,entry,card,dest)?1:0,success?1:0,"transfer result");
            eq(field.Pending.IndexOf(entry),success?-1:1,"claim or rollback in place");
            CardPileCmd.fail=0;
            int calls=CardPileCmd.moves;
            eq(await TryMove(player,field,entry,card,dest)?1:0,success?0:1,"repeat or retry");
            eq(CardPileCmd.moves-calls,success?0:1,"move once");
        }
        var query=new CardPile(PileType.Hand){Cards=[new()]};
        Postfix(PileType.Hand,player,ref query);
        eq(query==player.Hand?1:0,1,"ready alone is empty");
        query=new CardPile(PileType.Hand){Cards=[new(),new(){Pile=new(PileType.Other)}]};
        Postfix(PileType.Hand,player,ref query);
        eq(query.Cards.Count,2,"other mod hand preserved");
        player.Hand.Cards.Add(new(){Pile=player.Hand});
        query=new CardPile(PileType.Hand){Cards=[new()]};
        Postfix(PileType.Hand,player,ref query);
        eq(query==player.Hand?1:0,0,"normal nonempty hand untouched");
    }
}
'''
selection=source('Cultivate/CultivateHandSelection.cs')
plant_range=span(source('Cultivate/CultivateSystem.cs'),'private static async Task<int> PlantRangeFromHand','private static async Task<bool> PlantFromHand')
assert 'CultivateHandSelection.Choose' in plant_range and 'FromSimpleGrid' not in plant_range and 'TwoColumn' not in plant_range
script+=r'''
static class HandSelectionTest {
    class AbstractModel {}
    class CardSelectorPrefs {}
    class Control {
        public bool Visible=true;
        public enum MouseFilterEnum { Stop, Pass, Ignore }
        public MouseFilterEnum MouseFilter;
    }
    class NHandCardHolder { public Control Hitbox=new(); }
    class Owner { public Owner PlayerCombatState=>this; public State Hand=new(); }
    class CardModel {
        public Owner Owner=new(); public State? Pile; public bool Ready; public Control Original=new();
        public CardModel? PreviewOf;
        public CardModel MutableClone()=>new(){Owner=Owner,PreviewOf=this};
    }
    static class CultivateSystem { public static bool IsReadyCard(CardModel c)=>c.Ready; }
    static class ReadyHandUI {
        public static bool InCardPlay;
        public static void CancelActivePlay(){}
        public static Control OriginalHolder(CardModel c)=>c.Original;
    }
    static class GodotObject { public static bool IsInstanceValid(object o)=>true; }
    class NCard(CardModel card) {
        public CardModel Model=card;
        public static int Released;
        public static NCard Create(CardModel c)=>new(c);
        public object? GetParent()=>null;
        public void QueueFreeSafely()=>Released++;
    }
    class Holder(NCard node) { public NCard CardNode=node; public int Position,TargetPosition=1; public bool InSelectMode; }
    class NPlayerHand {
        public static NPlayerHand Instance=new();
        public bool IsInCardSelection;
        public Dictionary<CardModel,Holder> Views=new();
        public List<CardModel> Pick=new();
        public bool Fail;
        public bool IsInsideTree()=>true;
        public void CancelAllCardPlay(){}
        // RitsuLib intercepts NPlayerHand.Add for models still in the extra hand,
        // even if their existing holders are invisible. Also applies on deselection.
        public Holder Add(NCard n,int i){
            if(n.Model.Pile!=null && n.Model.Pile!=n.Model.Owner.Hand)
                throw new InvalidOperationException("The extra hand already contains another node for the card.");
            return Views[n.Model]=new(n);
        }
        public Holder? GetCardHolder(CardModel c)=>Views.GetValueOrDefault(c);
        public void RemoveCardHolder(Holder h)=>Views.Remove(h.CardNode.Model);
        public Task<List<CardModel>> SelectCards(CardSelectorPrefs prefs, Func<CardModel,bool> eligible,AbstractModel source){
            if(Views.Any(v=>v.Key.PreviewOf?.Original.Visible!=false || !v.Value.InSelectMode))throw new Exception("duplicate ready holders");
            if(Views.Keys.Any(v=>OriginalOf(v)!=v.PreviewOf))throw new Exception("hover must resolve to real combat card");
            if(Fail)throw new InvalidOperationException("selection interrupted");
            var chosen=Pick.Select(c=>Views.Keys.SingleOrDefault(v=>v.PreviewOf==c)??c).Where(eligible).ToList();
            foreach(var c in chosen.Where(c=>c.PreviewOf!=null)){
                var view=Views[c];
                RemoveCardHolder(view);
                Add(view.CardNode,-1).InSelectMode=true;
            }
            return Task.FromResult(chosen);
        }
    }
'''
assert 'RestoreSelectionInput(__instance, all);' in selection
guard=source('Patches/ReadyCardPlaySyncPatch.cs').split('class ReadyHandBlockNormalHandPatch')[1]
script+=span(guard,'    public static bool Prefix','\n}').replace('public static','private static')
script+=span(selection,'    private static NPlayerHand? _hand','    // Keep the previous').replace('internal static','private static')
script+=span(selection,'    private static async Task<List<CardModel>> SelectLocal','    // Keep two fans.')
assert 'DisabledOffset = Vector2.Zero' in adapter and 'float y = _restY + offset;' in adapter
fan=source('Cultivate/CultivateFanLayout.cs')
script+=span(fan,'    internal static bool TouchesCard','    // Measure the unshifted fan').replace('internal static','private static')
script+=span(fan,'    internal static float CrowdLift','    // Only the resting fan').replace('internal static','private static')
script+=span(adapter,'    internal static float RowY','    private static ModExtraHandCardTransform? Layout').replace('internal static','private static')
script+=r'''
    public static async Task Run(Action<int,int,string> eq) {
        var hand=NPlayerHand.Instance;
        var lowerHit=new NHandCardHolder();
        var upperHit=new NHandCardHolder();
        lowerHit.Hitbox.MouseFilter=Control.MouseFilterEnum.Ignore;
        ReadyHandUI.InCardPlay=true;
        RestoreSelectionInput(hand,[upperHit,lowerHit]);
        eq(Prefix(hand)?1:0,0,"drag still prevents double play");
        eq(lowerHit.Hitbox.MouseFilter==Control.MouseFilterEnum.Ignore?1:0,1,"drag keeps disabled hand");
        hand.IsInCardSelection=true;
        RestoreSelectionInput(hand,[upperHit,lowerHit]);
        eq(Prefix(hand)?1:0,1,"selection allowed before drag cleanup");
        eq(lowerHit.Hitbox.MouseFilter==Control.MouseFilterEnum.Stop?1:0,1,"first hand click after ready play");
        eq(upperHit.Hitbox.MouseFilter==Control.MouseFilterEnum.Stop?1:0,1,"ready click still allowed");
        ReadyHandUI.InCardPlay=false;
        hand.IsInCardSelection=false;
        eq(Prefix(hand)?1:0,1,"normal play restored");
        var normal=new CardModel(); normal.Pile=normal.Owner.Hand;
        var extra=new State();
        var a=new CardModel{Ready=true,Pile=extra};var b=new CardModel{Ready=true,Pile=extra};
        var stale=new CardModel();var other=new CardModel{Ready=true};
        foreach(var onlyReady in new[]{false,true}) {
            List<CardModel> lower=onlyReady?[]:[normal];
            hand.Pick=[b,normal,stale,other];
            var result=await SelectLocal(new(),new(),lower,[a,b,stale]);
            eq(result.Count,onlyReady?1:2,"mixed or empty-hand selection");
            eq(result.First()==b?1:0,1,"same-id ready instance preserved");
            eq(hand.Views.Count,0,"selection holders released");
            eq(a.Original.Visible && b.Original.Visible?1:0,1,"original holders restored");
        }
        hand.Pick=[b,normal,a];
        var mixed=await SelectLocal(new(),new(),[normal],[a,b]);
        eq(mixed.SequenceEqual(new[]{b,normal,a})?1:0,1,"cross-row selection order and original identity");
        eq(a.Pile==extra && b.Pile==extra && normal.Pile==normal.Owner.Hand?1:0,1,"selection never transfers cards");
        eq(mixed.Count(c=>c.PreviewOf!=null),0,"no preview in synced selection");
        eq(_originals==null?1:0,1,"hover mapping cleared on completion");
        hand.Pick=[normal];
        var lowerOnly=await SelectLocal(new(),new(),[normal],[a,b]);
        eq(lowerOnly.Single()==normal?1:0,1,"normal card chosen with ready row present");
        hand.Pick=[];
        eq((await SelectLocal(new(),new(),[normal],[a])).Count,0,"optional zero selection");
        hand.Fail=true;
        try {await SelectLocal(new(),new(),[normal],[b]);throw new Exception("expected interruption");}
        catch(InvalidOperationException ex) when(ex.Message=="selection interrupted"){}
        eq(hand.Views.Count,0,"interrupted holders removed");
        eq(b.Original.Visible && _hand==null && _ready.Count==0?1:0,1,"interrupted selection restored");
        eq(_originals==null && OriginalOf(normal)==normal?1:0,1,"hover mapping cleared on interruption");
        eq(NCard.Released,12,"each temporary node released once");
        eq(RowScale(0,1,false,0.8f)>0.60f?1:0,1,"single ready card slightly larger");
        eq(RowScale(0,4,true,0.8f)>0.8f?1:0,1,"short row hover");
        foreach(int count in new[]{5,8,10,12}){
            foreach(int index in new[]{0,count-1}){
                float size=RowScale(index,count,false,0.8f);
                eq(Math.Abs(size-0.60f)<0.001f?1:0,1,"crowded edge unchanged");
                eq(size==RowScale(index,count,true,0.8f)?1:0,1,"edge hover only lifts");
            }
            eq(RowScale(1,count,false,0.8f)<=0.68f?1:0,1,"resting hand size cap");
            eq(RowScale(1,count,true,0.8f)<=1f?1:0,1,"hover hand size cap");
        }
        eq(TouchesCard(0,0,1,1,1,0,0.6f)?1:0,1,"target over card");
        eq(TouchesCard(100,0,5,5,1,0,0.6f)?1:0,0,"target beside card");
        eq(TouchesCard(0,-140,50,8,1,0,0.6f)?1:0,1,"health bar overlaps top edge");
        eq(TouchesCard(0,-162,50,8,1,0,0.6f)?1:0,0,"bar clear of card");
        eq(TouchesCard(0,-146,50,24,1,0,0.6f)?1:0,1,"32px below bar overlaps card");
        eq(TouchesCard(0,-184,50,24,1,0,0.6f)?1:0,0,"extended area clear of card");
        eq(TouchesCard(110,-140,1,1,0.96f,-0.28f,0.6f)?1:0,0,"empty corner of tilted card");
        eq(TouchesCard(-105,-90,1,1,0.96f,-0.28f,0.6f)?1:0,1,"tilted card edge");
        float arcHeight=RowY(0,38,false)-RowY(0,-50,false);
        eq(arcHeight>60 && arcHeight<66?1:0,1,"shallower full fan");
        eq((int)CrowdLift(4),0,"sparse fan unchanged");
        eq((int)CrowdLift(7),12,"gradual lift");
        eq((int)CrowdLift(15),24,"crowded lift capped");
        foreach(float clearance in new[]{0f,23f,69f,23f,0f}){
            eq((int)(clearance+RecedeShift(1f,clearance,100f)),100,"one endpoint across successive turns");
            eq((int)RecedeShift(0f,clearance,100f),0,"restored to baseline");
            eq(RecedeShift(.5f,clearance,100f)==(100f-clearance)/2?1:0,1,"interpolate remaining distance only");
        }
        eq(RowY(0,38,true)==RowY(0,-50,true)?1:0,1,"common hover height");
        foreach(float height in new[]{720f,1080f,1440f})
            foreach(float arc in new[]{-59f,-50f,38f}) {
                float y=RowY(height,arc,false);
                eq(y>height-300 && y<=height-145?1:0,1,"outer card stays above bottom edge");
                eq(RowY(height,arc,true)<y-96?1:0,1,"hover clears lower fan");
            }
    }
}
class Check {
    static int checks;
    static void Eq(int x,int y,string name){if(x!=y)throw new Exception($"{name}: {x} != {y}");checks++;}
    static async Task Main(){
        HarvestPoolTest.Run(Eq);
        NetworkTests.Run(Eq);
        await AncientResourceTests.Run(Eq);
        await PineTests.Run(Eq);
        await AncientEffectsTest.Run(Eq);
        await AncientTimingTest.Run(Eq);
        await CropCardTests.Run(Eq);
        await ReadyTest.Run(Eq);
        await HandSelectionTest.Run(Eq);
        var seed=new SeedTest();
        foreach(int expectedValue in new[]{4,6,9}){
            if(expectedValue!=4){seed.CurrentUpgradeLevel++; seed.OnUpgrade();}
            Eq((int)seed.DynamicVars.Damage.Value,expectedValue,"seed damage");
            Eq((int)seed.DynamicVars.Block.Value,expectedValue,"seed block");
        }
        static ViridisConfigData Read(string json) =>
            System.Text.Json.JsonSerializer.Deserialize<ViridisConfigData>(json)!;
        var old=Read("""{"CardArtSet":1,"AllowMultiplayerCardsInCultivate":true,"ShowIsolatedSongCardsInLibrary":true}""");
        Eq(old.JirousuEnabled?1:0,0,"old config defaults to no punch");
        Eq(new ViridisConfigData().JirousuEnabled?1:0,0,"fresh config defaults to no punch");
        Eq(Read(System.Text.Json.JsonSerializer.Serialize(new ViridisConfigData{JirousuEnabled=true})).JirousuEnabled?1:0,1,"punch opt-in saved");
        Eq(old.CultivateOverlapOnly && old.CultivatePlayOverlapOnly?1:0,1,"old save overlap defaults");
        var custom=Read("""{"CultivateHoverDelay":0,"CultivateReturnDelay":2,"CultivateOverlapOnly":false}""");
        Eq(!custom.CultivateOverlapOnly && custom.CultivatePlayOverlapOnly?1:0,1,"removed delays ignored and hover preference retained");
        custom.CultivatePlayOverlapOnly=false;
        custom.CultivateOverlapOnly=true;
        var saved=Read(System.Text.Json.JsonSerializer.Serialize(custom));
        Eq(saved.CultivateOverlapOnly && !saved.CultivatePlayOverlapOnly?1:0,1,"independent settings round trip");
        AvoidanceTest.Run(Eq);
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
        // Test SIMPLE mode first (1:1 cancel, no Block/Vigor on loss, on-hit Anti-Stomp decay)
        ViridisSettings.HypeRuleMode = HypeRuleMode.Simple;
        await HypeSystem.GainKaozi(ctx,p,7);
        await HypeSystem.GainKaozi(ctx,p,7);
        Eq(K(),14,"double past seven");
        void Panel(int sign,string text)=>Eq(HypeCounterUI.Display==(sign,text)?1:0,1,"counter "+text);
        Panel(1,"考子 14");
        await c.GetPower<FusionKaoziPower>()!.AfterPlayerTurnStart(ctx,p);
        Eq(K(),13,"kaozi decay"); Eq(V(),14,"kaozi viewers"); Eq(c.Block,0,"simple no block on kaozi loss");
        Panel(1,"考子 13");
        await HypeSystem.GainAntiStomp(ctx,p,6);Eq(K(),7,"simple 1:1 partial cancel");Eq(A(),0,"partial no negative");Eq(c.Block,0,"simple no block");
        Panel(1,"考子 7");
        await HypeSystem.GainAntiStomp(ctx,p,20);Eq(A(),13,"simple 1:1 cross zero");Eq(K(),0,"old removed");
        Panel(-1,"反踩 13");
        await HypeSystem.GainAntiStomp(ctx,p,100);Eq(A(),113,"anti stack");
        Panel(-1,"反踩 113");
        await resin.OnPlay(ctx,new(p,victim));
        Eq(c.Vigor,113,"resin owner");Eq(victim.Vigor,113,"resin target");
        resin.Lethal=true;await resin.OnPlay(ctx,new(p,victim));
        Eq(c.Vigor,226,"resin on lethal");Eq(victim.Vigor,113,"skip dead enemy");Eq(A(),113,"stacks kept");
        var power=c.GetPower<FusionAntiStompPower>()!;
        var enemy=new Creature{Side=1};
        Task Hit(Creature? from,ValueProp prop,int hp,int block=0)=>power.AfterDamageReceived(ctx,c,new(hp+block,block,hp),prop,from,null);
        await Hit(enemy,ValueProp.Move,0,9);Eq(V(),70,"fully blocked");Eq(A(),112,"on-hit anti decay");
        await Hit(enemy,ValueProp.Move,3,2);await Hit(enemy,ValueProp.Move|ValueProp.IsAoe,1);Eq(V(),181,"each hit");Eq(A(),110,"two more decays");
        await Hit(enemy,ValueProp.Move,0);await Hit(c,ValueProp.Move,3);await Hit(null,ValueProp.Move,1);
        await Hit(enemy,ValueProp.Unblockable,3);await Hit(enemy,ValueProp.Unpowered,2);await Hit(enemy,ValueProp.Move|ValueProp.Unblockable,2);
        Eq(V(),450,"self and other damage count, zero ignored");Eq(A(),105,"5 valid hits decayed");
        power.SetAmount(3);
        await Hit(c,ValueProp.Unpowered,1);await Hit(c,ValueProp.Unpowered,1);
        Eq(V(),452,"each hit rounds down independently");Eq(A(),1,"3 -> 2 -> 1");
        power.SetAmount(1);await Hit(c,ValueProp.Unpowered,1);Eq(V(),452,"one stack gives zero");Eq(A(),0,"decayed to zero");
        await HypeSystem.GainAntiStomp(ctx,p,112);
        p.PlayerCombatState.Cards.Add(new RedSuperChat());await Hit(enemy,ValueProp.Move,5);
        Eq(V(),452,"red sc");p.PlayerCombatState.Cards.Clear();
        Eq(SoloRules.Exchange(HypeSystem.ConsumeViewer(p),true),455,"upgraded exchange");Eq(V(),0,"spent");
        Eq(SoloRules.Exchange(8,false),8,"normal exchange");Eq(SoloRules.Exchange(0,true),3,"empty upgrade");
        Eq(await HypeSystem.ClearPolarity(ctx,p),111,"clear for heal");Eq(A()+K(),0,"cleared");
        Panel(0,"");
        await HypeSystem.GainAntiStomp(ctx,p,23);await HypeSystem.GainKaozi(ctx,p,23);Eq(A()+K(),0,"simple exact cancel");
        Panel(0,"");
        await PowerCmd.Apply<FusionEssentialFlirtingPower>(ctx,c,1,c,null);
        await HypeSystem.GainKaozi(ctx,p,10);
        await HypeSystem.GainAntiStomp(ctx,p,5);Eq(K(),15,"simple flirting anti->kaozi 1x");Eq(A(),0,"converted anti");
        await HypeSystem.ClearPolarity(ctx,p);
        await HypeSystem.GainAntiStomp(ctx,p,10);
        await HypeSystem.GainKaozi(ctx,p,4);Eq(A(),14,"simple flirting two-way kaozi->anti");
        Panel(-1,"反踩 14");

        // Test FULL mode (2x cross-gain, Block on Kaozi loss, Vigor on Anti-Stomp loss, two-way EssentialFlirting)
        ViridisSettings.HypeRuleMode = HypeRuleMode.Full;
        var fp = new Player(); var fc = fp.Creature;
        await PowerCmd.Apply<FusionHypeCounterPower>(ctx,fc,0,fc,null);
        await HypeSystem.GainKaozi(ctx,fp,5);
        await HypeSystem.GainAntiStomp(ctx,fp,2); // doubled to 4, cancels 4 kaozi -> 1 kaozi + 4 block
        Eq(HypeSystem.KaoziStacks(fp),1,"full 2x anti cancels 4 kaozi");
        Eq(fc.Block,4,"full block on kaozi loss");
        await HypeSystem.GainAntiStomp(ctx,fp,3); // doubled to 6, cancels 1 kaozi -> 5 anti + 1 block
        Eq(HypeSystem.AntiStompStacks(fp),5,"full cross zero anti");
        Eq(fc.Block,5,"full block accumulated");
        await HypeSystem.GainKaozi(ctx,fp,1); // doubled to 2, cancels 2 anti -> 3 anti + 2 vigor
        Eq(HypeSystem.AntiStompStacks(fp),3,"full 2x kaozi cancels 2 anti");
        Eq(fc.GetPower<VigorPower>()!.Amount,2,"full vigor on anti loss");
        await PowerCmd.Apply<FusionEssentialFlirtingPower>(ctx,fc,1,fc,null);
        await HypeSystem.GainKaozi(ctx,fp,2); // doubled to 4 & converts to anti -> 7 anti
        Eq(HypeSystem.AntiStompStacks(fp),7,"full flirting two-way 2x");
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
        int beforeReady=CultivateSystem.ReadyCount;
        Eq(await CultivateSystem.MatureAll(ctx,p,ready),1,"one matured crop");
        Eq(ready.Pending.Count(x=>x.IsReady && x.ReadyCard!=null),3,"farmer extra products");
        Eq(await CultivateSystem.MatureAll(ctx,p,ready),0,"no duplicate maturity");
        Eq(CultivateSystem.ReadyCount-beforeReady,3,"one real extra hand card per product");
        await ready.AfterSideTurnEnd(ctx,CombatSide.Player,[victim]);
        Eq(CultivateSystem.Discarded,0,"skip ally end");
        await ready.AfterSideTurnEnd(ctx,CombatSide.Player,[c]);
        Eq(CultivateSystem.Discarded,3,"only ready cards to discard");
        Eq(CultivateSystem.PermanentTriggers,1,"permanent trigger");
        Eq(ready.Pending.Count,2,"growing and permanent kept");
        var coinOwner=new Player();
        coinOwner.Creature.CombatState=new State();
        await PowerCmd.Apply<FusionHypeCounterPower>(ctx,coinOwner.Creature,0,coinOwner.Creature,null);
        HypeSystem.Add(coinOwner,4);
        var coin=new CoinTest();
        DamageCmd.ResultsForAttack=[[new(20,0,7){OverkillDamage=13}]];
        await coin.OnPlay(ctx,new(coinOwner));
        Eq(coinOwner.Gold,20,"lethal coin pays full displayed damage even without history");
        DamageCmd.ResultsForAttack=[[new(20,5,15),new(20,20,0),new(20,0,3){OverkillDamage=17}]];
        await coin.OnPlay(ctx,new(coinOwner));
        Eq(coinOwner.Gold,55,"sum all displayed numbers once, after block");
        DamageCmd.ResultsForAttack=[[new(20,5,7){OverkillDamage=8}]];
        await coin.OnPlay(ctx,new(coinOwner));
        Eq(coinOwner.Gold,70,"partially blocked lethal hit pays 15");
        DamageCmd.ResultsForAttack=[[new(20,20,0)]];
        await coin.OnPlay(ctx,new(coinOwner));
        Eq(coinOwner.Gold,70,"fully blocked pays nothing");
        DamageCmd.ResultsForAttack=[[new(20,0,4){OverkillDamage=16,Receiver=new(){Monster=new Osty()}},
            new(20,0,3){OverkillDamage=17,Receiver=new(){Monster=new Wuppy()}}]];
        await coin.OnPlay(ctx,new(coinOwner));
        Eq(coinOwner.Gold,77,"match native damage number exceptions");
        coinOwner.Gold=int.MaxValue-1;
        await coin.OnPlay(ctx,new(coinOwner));
        Eq(coinOwner.Gold,int.MaxValue,"coin cap");
        foreach(int level in new[]{1,2}){
            var owner=new Player();
            owner.Creature.CombatState=new State();
            var powerCard=new LikeTest();
            if(level==2) powerCard.IsUpgraded=true;
            if(level==2) powerCard.OnUpgrade();
            await powerCard.OnPlay(ctx,new(owner));
            Eq(owner.PlayerCombatState.Cards.Count,level==2?3:2,"two joys (+1 draw if upgraded)");
            Eq(owner.PlayerCombatState.Cards.Count(x=>x is Joy && !x.IsUpgraded),level==2?3:2,"no upgraded joy");
            await owner.Creature.GetPower<FusionLikeYouPower>()!.AfterCardPlayed(ctx,new(owner){Card=new Joy()});
            Eq(HypeSystem.KaoziStacks(owner),level,"like you kaozi per joy");
            var roots=new Tenacity{Amount=level,Owner=owner.Creature};
            var seedling=new CardModel();
            await roots.OnCultivated(ctx,owner,seedling);
            Eq(owner.Creature.GetPower<PlatingPower>()!.Amount,level,"playable gives plating");
            Eq(owner.Creature.GetPower<DexterityPower>()?.Amount??0,0,"playable no dexterity");
            seedling.Keywords.Add(CardKeyword.Unplayable);
            await roots.OnCultivated(ctx,owner,seedling);
            Eq(owner.Creature.GetPower<PlatingPower>()!.Amount,level,"unplayable no additional plating");
            Eq(owner.Creature.GetPower<DexterityPower>()!.Amount,level,"unplayable gives dexterity");
        }
        var gardener=new Player();
        var joy=new CardPlay(gardener){Card=new Joy()};
        var like=new FusionLikeYouPower{Owner=gardener.Creature,Amount=2};
        await like.AfterCardPlayed(ctx,new(gardener));
        await like.AfterCardPlayed(ctx,new(p){Card=new Joy()});
        Eq(HypeSystem.KaoziStacks(gardener),0,"unrelated and ally cards");
        await like.AfterCardPlayed(ctx,joy);
        Eq(HypeSystem.KaoziStacks(gardener),2,"stacked joy");
        var rose=new FusionYellowRosePower{Owner=gardener.Creature,SkillStacks=1,AnyCardStacks=2};
        await rose.AfterCardPlayed(ctx,new(gardener){Card=new CardModel{Type=CardType.Skill}});
        await rose.AfterCardPlayed(ctx,new(gardener){Card=new CardModel{Type=CardType.Attack}});
        await rose.AfterCardPlayed(ctx,new(p){Card=new CardModel{Type=CardType.Skill}});
        Eq(gardener.Creature.GetPower<ThornsPower>()!.Amount,5,"skill gets 3, attack gets 2, ally gets 0");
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
# Additional checks for merged 0.7.3-merryXmas features & bug fixes
char_patch = source('Patches/CharacterSelectHypeModePatch.cs')
assert 'typeof(NCharacterSelectScreen)' in char_patch and 'typeof(NCustomRunScreen)' in char_patch
assert 'NCharacterSelectButton charSelectButton' not in char_patch
assert 'reward_skip_button.png' in char_patch and 'ModeDesc' not in char_patch
inspect_src = source('Cultivate/CultivateFanInspect.cs')
assert all(k in inspect_src for k in ('NCapstoneContainer', 'NModalContainer', 'NOverlayStack', 'Paused'))
assert 'AnimHideInstantly()' in span(source('Patches/CultivateTwoColumnSelectPatch.cs'), 'root.TreeExiting', '__instance.AddChild(root);')
assert 'ViridisSettings.IsFullHypeMode' in span(source('Hype/HypeCardPreview.cs'), 'internal static PolarityBadgeKind ResolveBadge', 'private static bool WillGainAntiStompOnPlay')
hype_vars_src = source('Hype/HypeGainVars.cs')
assert 'ViridisSettings.IsFullHypeMode' in hype_vars_src and 'FusionEssentialFlirtingPower' in hype_vars_src
sss_src = body('Cards/SlowStartSong.cs', 'SlowStartSong')
assert 'base(2, CardType.Power' in sss_src and '10' in sss_src
assert 'PileType.Hand' not in sss_src
with tempfile.TemporaryDirectory() as folder:
    d=Path(folder)
    loc=root/'assets/localization/zhs'
    labels=json.loads((loc/'card_keywords.json').read_text(encoding='utf-8-sig'))
    assert labels['VIRIDIS_SETTINGS_STREAMER_MODE.description']=='假如你是主播，千万千万千万千万不要关闭该模式，否则可能造成严重后果。'
    (d/'cards.json').write_bytes((loc/'cards.json').read_bytes())
    (d/'Check.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net9.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><OutputType>Exe</OutputType><Nullable>enable</Nullable><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>')
    (d/'Program.cs').write_text(script,encoding='utf-8')
    subprocess.run([os.getenv('STS2_DOTNET','dotnet'),'run','--project',str(d/'Check.csproj')],cwd=d,check=True)
