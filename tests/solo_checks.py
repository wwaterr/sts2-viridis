"""Compile the production turn, stack, overflow, batching and damage handlers against deterministic doubles."""
import os, re, subprocess, tempfile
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
record LocString(string File, string Key);
class AbstractModel {}
class PlayerChoiceContext {}
class BlockingPlayerChoiceContext : PlayerChoiceContext {}
record ModelId(int Number);
class CardModel : AbstractModel { public State? Pile {get;set;} public ModelId Id=new(1); public bool Owned=true; }
enum ModelVisibility { NotSeen, Visible }
static class ModelDb { public static CardModel[] AllCards = [new(),new(){Id=new(2),Owned=false}]; }
static class CompendiumScope { public static bool IsViridis(CardModel c)=>c.Owned; }
static class ViridisSettings { public static CompendiumDebugMode CompendiumMode; }
class RedSuperChat : CardModel {}
class ForgotToWater : CardModel {}
class Planting {
    public bool Permanent;
    public bool IsReady;
    public int TurnsLeft;
    public int Count = 1;
    public int X = 1;
    public CardModel? ReadyCard;
    public string Title = "";
}
class State {
    public int TurnNumber=1;
    public CombatSide CurrentSide=CombatSide.Player;
    public State Hand=>this;
    public List<CardModel> Cards=new();
}
class Player {
    public State PlayerCombatState=new();
    public AbstractModel Character=new();
    public Creature Creature;
    public Player(){Creature=new(){Player=this, CombatState=PlayerCombatState};}
}
class Creature {
    public bool IsAlive=true;
    public int Vigor;
    public int Side;
    public Player? Player;
    public State CombatState=new();
    public Dictionary<Type,Power> Powers=new();
    public T? GetPower<T>() where T:Power => Powers.GetValueOrDefault(typeof(T)) as T;
}
class Power : AbstractModel {
    public Creature Owner=null!;
    public int Amount;
    public void SetAmount(int n)=>Amount=n;
    public void Flash(){}
}
class PowerModel : Power {}
class FusionHypeCounterPower : Power {
    internal int HalfAmount { get; private set; }
    internal void SetHalfAmount(int half) { HalfAmount = Math.Max(0, half); SetAmount(HalfAmount / 2); }
}
class FusionTempStrengthPower : Power {}
class FusionEssentialFlirtingPower : Power {}
class FusionCoinStreamPower : Power {
    public int GoldEvents;
    public int TotalWholeGained;
    public Task OnHypeGained(int n){ GoldEvents++; TotalWholeGained += n; return Task.CompletedTask; }
}
class VigorPower : Power {}
static class TaskHelper {public static void RunSafely(Task t)=>t.GetAwaiter().GetResult();}
static class HypeCounterUI {public static void Refresh(Player? p){}}
static class PolarityBarUI {
    public static int KaoziOverflows, AntiOverflows;
    public static void Refresh(Player? p){}
    public static void NotifyOverflow(Player? p, bool isKaozi){ if(isKaozi) KaoziOverflows++; else AntiOverflows++; }
}
static class LeafCompanion {public static void Dive(Player p){}}
static class Log { public static void Info(string s){} }
record CardPlay(Player Player, Creature? Target=null);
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
class FusionCultivateFieldPower:Power {}
static class CultivatePileUI {
    public static void Refresh(Player p){}
    public static void CancelActivePlay(){}
}
static class CultivateFlags {
    public static bool Enabled=true;
    public static bool CanCultivate(Player p)=>Enabled;
}
static class PlayerCmd {
    public static int Energy,Ends;
    public static Task GainEnergy(int n,Player p){Energy+=n;return Task.CompletedTask;}
    public static void EndTurn(Player p,bool canBackOut){if(canBackOut)throw new Exception();Ends++;}
}
static class PowerCmd {
    public static Task Remove(Power p){p.Owner.Powers.Remove(p.GetType());return Task.CompletedTask;}
    public static Task Apply<T>(PlayerChoiceContext ctx, Creature c, decimal n,Creature owner,CardModel? card) where T:Power,new(){
        var x=c.GetPower<T>()??new T{Owner=c};
        x.Amount+=(int)n;
        if(x is VigorPower) c.Vigor+=(int)n;
        c.Powers[typeof(T)]=x;
        return Task.CompletedTask;
    }
}
record DamageResult(int TotalDamage,int BlockedDamage,int UnblockedDamage);
'''
script+=source('Hype/SoloRules.cs').split('namespace Viridis.Hype;')[1]
cs=source('Cultivate/CultivateSystem.cs')
script+='static class CultivateSystem {\n'
script+='    public static List<CardModel> Planted=new();\n'
script+='    public static List<(int Min, int Max)> Batches=new();\n'
script+='    public static int Grown,MatureCalls,AutoHarvestCalls;\n'
script+='    public static Task Cultivate(PlayerChoiceContext ctx,Player p,CardModel card){ Planted.Add(card);card.Pile?.Cards.Remove(card);card.Pile=null;return Task.CompletedTask; }\n'
script+='    public static Task<int> Grow(PlayerChoiceContext ctx,Player p,int n){Grown+=n;return Task.FromResult(0);}\n'
script+='    public static Task<int> MatureAll(PlayerChoiceContext ctx,Player p,Field f){MatureCalls++;return Task.FromResult(0);}\n'
script+='    public static Task AutoHarvestReadyToDiscard(PlayerChoiceContext ctx,Player p,Field f){AutoHarvestCalls++;return Task.CompletedTask;}\n'
script+='    public static Task TriggerPermanents(PlayerChoiceContext ctx,Player p,Field f){return Task.CompletedTask;}\n'
script+='    private static Task<bool> PlantFromHand(PlayerChoiceContext ctx, Player player, AbstractModel source, int extraTurns, bool harvestImmediately, int extraCopies=0){ Batches.Add((1,1)); return Task.FromResult(true); }\n'
script+='    private static Task<int> PlantRangeFromHand(PlayerChoiceContext ctx, Player player, AbstractModel source, int minCount, int maxCount, int extraTurns){ Batches.Add((minCount, maxCount)); return Task.FromResult(maxCount); }\n'
script+='    public static int MaturePending(Player p, Field f) { int bonus = p.Creature.GetPower<FusionFarmerFormPower>()?.Amount ?? 0; int matured = 0; foreach (var crop in f.Pending.Where(x => !x.Permanent && !x.IsReady && x.TurnsLeft <= 0).ToList()) { int idx = f.Pending.IndexOf(crop); if (idx < 0) continue; f.Pending.RemoveAt(idx); int yield = Math.Max(1, crop.Count + bonus); for (int i = 0; i < yield; i++) f.Pending.Insert(idx + i, new Planting { IsReady = true, TurnsLeft = 0, ReadyCard = new CardModel() }); matured++; } return matured; }\n'
script+='    public static void AutoHarvestPending(Player p, Field f) { foreach (var crop in f.Pending.Where(x => x.IsReady && x.ReadyCard is not null).ToList()) { if (!f.Pending.Remove(crop)) continue; p.PlayerCombatState.Cards.Add(crop.ReadyCard!); f.HarvestCount++; } }\n'
script+='    public static void PlayReady(Player p, Field f, Planting crop) { if (!crop.IsReady || crop.ReadyCard is null || !f.Pending.Remove(crop)) return; f.HarvestCount++; }\n'
script+='    public static int PileCount(Player p) => p.Creature.GetPower<Field>()?.Pending.Count ?? 0;\n'
script+='    public static bool IsHarvestBlocked(Player? player) => player?.PlayerCombatState?.Hand.Cards.Any(c => c is ForgotToWater) == true;\n'
script+=span(cs,'    private sealed class HandCultivateBatch','    /// <summary>栽培一张手牌，并把它的若干复制一并放进栽培区。')
script+='}\n'

h=source('Hype/HypeSystem.cs')
script+=span(h,'public static class HypeSystem','    internal static string LeafMood').replace('public static class','static class')
script+='    private static bool IsPlayerTurn(Player player) => player.Creature?.CombatState?.CurrentSide == CombatSide.Player;\n'
script+=span(h,'    public static void Add(','    public static void RefreshPolarityDependents(')
script+='    static void RefreshPolarityDependents(Player? p){}\n'
script+=h[h.index('    private static int ConsumeOverflow('):]

for name in ('AntiStomp','Kaozi'):
    s=source('Hype/'+name+'Power.cs')
    script+='class Fusion'+name+'Power:PowerModel{\n'+span(s,'    public override '+('Task AfterDamageReceived' if name=='AntiStomp' else 'async Task AfterPlayerTurnStart('),'    public override async Task AfterPowerAmountChanged').replace('public override','public')+'}\n'
smug=body('Powers/ReworkPowers.cs','FusionSmugVillagerPower')
script+='class FusionSmugVillagerPower:Power{\n'+span(smug,'public int UpgradedStacks','    public override LocString')
script+=smug[smug.index('private int _lastHarvest'):].replace('public override','public')+'\n'
resin=body('Cards/PayoffCards.cs','ResinShell')
for name,var,start,upgrade in [('LeafLitter','Block',9,4),('FlowerBud','Damage',4,2),('ResinShell','Damage',20,5)]:
    card=resin if name=='ResinShell' else body('Cards/UncommonCards.cs',name)
    assert f'new {var}Var({start}m,' in card and f'DynamicVars.{var}.UpgradeValueBy({upgrade}m)' in card
    if name=='LeafLitter': assert 'base(2, CardType.Skill' in card
script=script.replace('RESIN_BASE',re.search(r'DamageVar\((\d+)m',resin)[1])
script+='class ResinShell:ResinModel{\n'+resin[resin.index('    protected override async Task OnPlay'):].replace('protected override','public')+'\n'
script+='class Underworked:CardModel{\n'+span(body('Cards/ReworkCards2.cs','Underworked'),'    protected override async Task OnPlay','    protected override void OnUpgrade').replace('protected override','public')+'}\n'
script+='class Field:Power{public List<Planting> Pending=new();public int HarvestCount;private bool _harvestBlockedAtTurnEnd;\n'+span(source('Cultivate/CultivateFieldPower.cs'),'    public override Task BeforeSideTurnEndVeryEarly','    /// <summary>己方回合结束时').replace('public override','public')+'\n}\n'
script+='class FusionRootNetworkPower:Power{\n'+span(source('Cultivate/CultivatePowers.cs'),'    public override async Task BeforeSideTurnEnd','}\n\n/// <summary>千年古树').replace('public override','public').replace('Pile(player)','CultivateSystem.PileCount(player)').replace('Block(player, Amount)','Task.Run(()=>{player.Creature.Vigor+=Amount;})')+'}\n'
script+='class FusionGreenFriendsPower:Power{public int TargetTurn;\n'+span(body('Powers/ReworkPowers.cs','FusionGreenFriendsPower'),'    public override async Task AfterPlayerTurnStart','\n}').replace('public override','public')+'\n}\n'
settings=source('Config/ViridisSettings.cs')
script+=span(settings,'public enum CardArtSet','public static class ViridisSettings')
grid=span(source('Patches/CompendiumAllSeenPatch.cs'),'public static class CompendiumCardLibraryAllSeenPatch','/// <summary>')
script+='\n'.join(line for line in grid.replace('public static class','static class').splitlines() if not line.strip().startswith('[Harmony'))
script+=r'''
class Check {
    static int checks;
    static void Eq(int x,int y,string name){if(x!=y)throw new Exception($"{name}: {x} != {y}");checks++;}
    static void EqStr(string x,string y,string name){if(x!=y)throw new Exception($"{name}: '{x}' != '{y}'");checks++;}
    static async Task Main(){
        static ViridisConfigData Read(string json) =>
            System.Text.Json.JsonSerializer.Deserialize<ViridisConfigData>(json)!;
        var old=Read("""{"CardArtSet":1,"AllowMultiplayerCardsInCultivate":true,"ShowIsolatedSongCardsInLibrary":true}""");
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
            Eq(old.CardArtSet==CardArtSet.Alternate && old.AllowMultiplayerCardsInCultivate?1:0,1,"other preferences");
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
        int VH()=>HypeSystem.GetHalfAmount(p);

        // --- 考子 10->6 溢流与 (Min, Max) 合批 ---
        CultivateSystem.Batches.Clear();
        await HypeSystem.GainKaozi(ctx,p,6);
        Eq(K(),6,"kaozi 6 no overflow");
        Eq(CultivateSystem.Batches.Count,0,"no cultivate yet");

        // 模拟出牌窗口：6 考子时获得 4 考子（10->6，触发 1 次非强制栽培）并强制栽培 2 张手牌 -> 合并为 (2, 3)
        CultivateSystem.BeginHandCultivateBatch(p);
        await HypeSystem.GainKaozi(ctx,p,4);
        await CultivateSystem.CultivateFromHand(ctx,p,new CardModel());
        await CultivateSystem.CultivateFromHand(ctx,p,new CardModel());
        Eq(K(),6,"kaozi 10 rebounded to 6");
        await CultivateSystem.EndAndFlushHandCultivateBatch(ctx,p);
        Eq(CultivateSystem.Batches.Count,1,"single merged batch");
        Eq(CultivateSystem.Batches[0].Min,2,"batch min 2");
        Eq(CultivateSystem.Batches[0].Max,3,"batch max 3");

        // 多次连续溢流：6 + 8 = 14 -> 10 -> 6 (2 次非强制栽培 0..2)
        CultivateSystem.Batches.Clear();
        await HypeSystem.GainKaozi(ctx,p,8);
        Eq(K(),6,"kaozi 14 double overflow to 6");
        Eq(CultivateSystem.Batches.Count,1,"immediate optional batch");
        Eq(CultivateSystem.Batches[0].Min,0,"optional min 0");
        Eq(CultivateSystem.Batches[0].Max,2,"optional max 2");

        // 回合外考子超过 10：暂不弹窗，留待回合开始检定并合并回合初栽培
        CultivateSystem.Batches.Clear();
        p.PlayerCombatState.CurrentSide=CombatSide.Enemy;
        await HypeSystem.GainKaozi(ctx,p,6); // 6+6 = 12
        Eq(K(),12,"off-turn kaozi holds >9");
        Eq(CultivateSystem.Batches.Count,0,"off-turn no prompt");
        p.PlayerCombatState.CurrentSide=CombatSide.Player;
        p.PlayerCombatState.TurnNumber++;
        CultivateSystem.BeginHandCultivateBatch(p);
        await c.GetPower<FusionKaoziPower>()!.AfterPlayerTurnStart(ctx,p); // 12->8 (1 opt), +8 viewer, decay 8->7
        await CultivateSystem.CultivateFromHand(ctx,p,new CardModel()); // 模拟园艺工具强制 1
        await CultivateSystem.EndAndFlushHandCultivateBatch(ctx,p);
        Eq(K(),7,"start overflow 12->8 then decay->7");
        Eq(V(),8,"start viewer uses post-overflow 8");
        Eq(CultivateSystem.Batches.Count,1,"turn-start merged");
        Eq(CultivateSystem.Batches[0].Min,1,"turn-start min 1");
        Eq(CultivateSystem.Batches[0].Max,2,"turn-start max 2");

        // --- 抵消 + 反踩 10->6 溢流得 8 活力 ---
        await HypeSystem.GainAntiStomp(ctx,p,6);Eq(K(),1,"partial cancel");Eq(A(),0,"partial no negative");
        await HypeSystem.GainAntiStomp(ctx,p,10);Eq(A(),9,"anti cross zero 9");Eq(K(),0,"old removed");
        // 9 + 12 = 21 -> 17 -> 13 -> 9 (3 次溢流 = 24 活力)
        c.Vigor=0;
        await HypeSystem.GainAntiStomp(ctx,p,12);
        Eq(A(),9,"anti 21 triple overflow to 9");
        Eq(c.Vigor,24,"triple overflow vigor 24");

        // Resin uses current anti stacks (9)
        await resin.OnPlay(ctx,new(p,victim));
        Eq(c.Vigor,33,"resin owner");Eq(victim.Vigor,9,"resin target");
        resin.Lethal=true;await resin.OnPlay(ctx,new(p,victim));
        Eq(c.Vigor,42,"resin on lethal");Eq(victim.Vigor,9,"skip dead enemy");Eq(A(),9,"stacks kept");

        // 回合初反踩衰减（AfterPlayerTurnStart）
        var antiPower=c.GetPower<FusionAntiStompPower>()!;
        await antiPower.AfterPlayerTurnStart(ctx,p);Eq(A(),8,"anti decay at turn start");

        // --- 0.5 同接精度：任意伤害获层数一半 ---
        HypeSystem.ConsumeViewer(p);
        await HypeSystem.LoseAntiStomp(ctx,p,3); // 8 -> 5
        Eq(A(),5,"anti set to 5");
        var coin=new FusionCoinStreamPower{Owner=c};c.Powers[typeof(FusionCoinStreamPower)]=coin;
        var enemy=new Creature{Side=1};
        Task Hit(Creature? from,ValueProp prop,int hp,int block=0)=>antiPower.AfterDamageReceived(ctx,c,new(hp+block,block,hp),prop,from,null);
        await Hit(enemy,ValueProp.Move,0,9); // 格挡也触发 +2.5
        Eq(VH(),5,"half 5");Eq(V(),2,"floor 2");EqStr(HypeSystem.FormatAmount(p),"2","format floors 2.5->2");
        Eq(coin.TotalWholeGained,2,"coin gained 2 on 2.5");
        await Hit(c,ValueProp.Unblockable,3); // 自伤/生命流失也触发 +2.5 -> 5.0
        Eq(VH(),10,"half 10");Eq(V(),5,"whole 5");EqStr(HypeSystem.FormatAmount(p),"5","format 5");
        Eq(coin.TotalWholeGained,5,"coin gained total 5 on 5.0");
        await Hit(enemy,ValueProp.Move,0,0); // 0 伤不触发
        Eq(VH(),10,"zero damage skipped");
        p.PlayerCombatState.Cards.Add(new RedSuperChat());
        await Hit(enemy,ValueProp.Move,5);
        Eq(VH(),10,"red sc blocks gain");
        p.PlayerCombatState.Cards.Clear();
        Eq(HypeSystem.ConsumeViewer(p),5,"consume whole");Eq(VH(),0,"half cleared");
        c.Powers.Remove(typeof(FusionCoinStreamPower));

        // 0.5 + 0.5 跨整测试：5 层时奇数次 2.5，消费清零含尾数
        await Hit(enemy,ValueProp.Move,1);
        EqStr(HypeSystem.FormatAmount(p),"2","display floors 2.5->2 before consume");
        Eq(SoloRules.Exchange(HypeSystem.ConsumeViewer(p),true),5,"upgraded exchange floors 2.5->2 +3");
        Eq(VH(),0,"half zeroed after exchange");

        Eq(await HypeSystem.ClearPolarity(ctx,p),5,"clear for heal");Eq(A()+K(),0,"cleared");
        await HypeSystem.GainAntiStomp(ctx,p,4);await HypeSystem.GainKaozi(ctx,p,4);Eq(A()+K(),0,"exact cancel");
        await PowerCmd.Apply<FusionEssentialFlirtingPower>(ctx,c,1,c,null);
        CultivateSystem.Batches.Clear();
        await HypeSystem.GainAntiStomp(ctx,p,11); // 转为考子 11 -> 溢流 1 次至 7
        Eq(K(),7,"conversion + overflow 11->7");Eq(A(),0,"converted anti");
        Eq(CultivateSystem.Batches.Count,1,"converted overflow cultivated");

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
        await field.AfterPlayerTurnStart(ctx,p);Eq(CultivateSystem.MatureCalls,1,"ordinary start");
        await PowerCmd.Apply<FusionFarmerFormPower>(ctx,c,2,c,null);
        await field.BeforeSideTurnEndVeryEarly(ctx,CombatSide.Player,[c]);
        Eq(field.Pending[0].TurnsLeft,2,"only normal countdown");Eq(field.Pending[1].TurnsLeft,3,"permanent");
        await field.AfterPlayerTurnStart(ctx,p);Eq(CultivateSystem.Grown,2,"stacked start growth");
        Eq(CultivateSystem.MatureCalls,1,"no duplicate mature");

        // --- 待收获 (Ready to Harvest) 生命周期 & 网上邻居优先于回合末自动收获 ---
        var rf=new Field{Owner=c,Pending=[new(){TurnsLeft=1},new(){TurnsLeft=2}]};
        c.Powers[typeof(Field)]=rf;
        await rf.BeforeSideTurnEndVeryEarly(ctx,CombatSide.Player,[c]);
        Eq(rf.Pending[0].TurnsLeft,0,"countdown reached 0 at turn end");
        Eq(rf.Pending[0].IsReady?1:0,0,"not ready until next turn start");
        Eq(rf.HarvestCount,0,"not harvested yet");
        Eq(CultivateSystem.MaturePending(p,rf),1,"one crop matured");
        Eq(rf.Pending.Count(x=>x.IsReady),3,"farmer form bonus yields 3 independent ready cards");
        Eq(rf.Pending.Count,4,"ready cards still in cultivate pile");
        Eq(rf.HarvestCount,0,"still not harvested before play or turn end");
        var firstReady=rf.Pending.First(x=>x.IsReady);
        CultivateSystem.PlayReady(p,rf,firstReady);
        Eq(rf.Pending.Count,3,"played ready card left cultivate pile");
        Eq(rf.HarvestCount,1,"played ready card counted as harvest");
        var witheredReady=rf.Pending.First(x=>x.IsReady);
        rf.Pending.Remove(witheredReady);
        Eq(rf.Pending.Count,2,"withered ready card removed");
        Eq(rf.HarvestCount,1,"wither does not increment harvest count");
        c.Vigor=0;
        var rootNet=new FusionRootNetworkPower{Owner=c,Amount=3};
        await rootNet.BeforeSideTurnEnd(ctx,CombatSide.Player,[c]);
        Eq(c.Vigor,6,"root network counted ready card before auto-harvest (2*3)");
        p.PlayerCombatState.Cards.Clear();
        CultivateSystem.AutoHarvestPending(p,rf);
        Eq(p.PlayerCombatState.Cards.Count,1,"unplayed ready card went to discard pile");
        Eq(rf.Pending.Count,1,"only growing card remains");
        Eq(rf.HarvestCount,2,"auto-harvest counted as harvest");

        // 绿友会：在目标回合内持续存在，超过目标回合开始时才移除
        var gf=new FusionGreenFriendsPower{Owner=c,Amount=1,TargetTurn=p.PlayerCombatState.TurnNumber};
        c.Powers[typeof(FusionGreenFriendsPower)]=gf;
        await gf.AfterPlayerTurnStart(ctx,p);
        Eq(c.GetPower<FusionGreenFriendsPower>() is not null?1:0,1,"green friends persists during target turn");
        p.PlayerCombatState.TurnNumber++;
        await gf.AfterPlayerTurnStart(ctx,p);
        Eq(c.GetPower<FusionGreenFriendsPower>() is null?1:0,1,"green friends removed after target turn");

        // FlushHandCultivateBatchNow：立即结算且保持批次深度（如人怎么这么坏+）
        CultivateFlags.Enabled=true;
        CultivateSystem.Batches.Clear();
        CultivateSystem.BeginHandCultivateBatch(p);
        await CultivateSystem.CultivateFromHand(ctx,p,new CardModel());
        await CultivateSystem.CultivateFromHand(ctx,p,new CardModel());
        Eq(CultivateSystem.Batches.Count,0,"batched before flush");
        await CultivateSystem.FlushHandCultivateBatchNow(ctx,p);
        Eq(CultivateSystem.Batches.Count,1,"flushed immediately");
        Eq(CultivateSystem.Batches[0].Min,2,"flushed min 2");
        Eq(CultivateSystem.Batches[0].Max,2,"flushed max 2");
        await CultivateSystem.EndAndFlushHandCultivateBatch(ctx,p);
        Eq(CultivateSystem.Batches.Count,1,"end batch does not double-flush");

        // 可选栽培（0..1）若选择 0 张不会产生栽培调用
        CultivateSystem.Batches.Clear();
        await CultivateSystem.EnqueueOptionalHandCultivate(ctx,p,1,new CardModel());
        Eq(CultivateSystem.Batches.Count,1,"optional cultivate queued");
        Eq(CultivateSystem.Batches[0].Min,0,"optional min allows skip");
        Eq(CultivateSystem.Batches[0].Max,1,"optional max 1");

        // --- InvertPolarity（已回旋）与 ForgotToWater（忘记浇水！）---
        await HypeSystem.ClearPolarity(ctx,p);
        c.Powers.Remove(typeof(FusionEssentialFlirtingPower));
        await HypeSystem.GainKaozi(ctx,p,5);
        await HypeSystem.InvertPolarity(ctx,p);
        Eq(K(),0,"invert kaozi->0");Eq(A(),5,"invert kaozi->anti 5");
        await HypeSystem.InvertPolarity(ctx,p);
        Eq(K(),5,"invert anti->kaozi 5");Eq(A(),0,"invert anti->0");
        await HypeSystem.ClearPolarity(ctx,p);
        await HypeSystem.InvertPolarity(ctx,p);
        Eq(K()+A(),0,"invert zero no-op");
        p.PlayerCombatState.Hand.Cards.Clear();
        Eq(CultivateSystem.IsHarvestBlocked(p)?1:0,0,"not blocked without ForgotToWater");
        p.PlayerCombatState.Hand.Cards.Add(new ForgotToWater());
        Eq(CultivateSystem.IsHarvestBlocked(p)?1:0,1,"blocked with ForgotToWater");
        p.PlayerCombatState.Hand.Cards.Clear();

        Console.WriteLine($"{checks} checks passed");
    }
}
'''
with tempfile.TemporaryDirectory() as folder:
    d=Path(folder)
    (d/'Check.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net9.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><OutputType>Exe</OutputType><Nullable>enable</Nullable><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>')
    (d/'Program.cs').write_text(script,encoding='utf-8')
    subprocess.run([os.getenv('STS2_DOTNET','dotnet'),'run','--project',str(d/'Check.csproj')],cwd=d,check=True)
