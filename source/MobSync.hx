import flash.system.ApplicationDomain;
import flash.utils.Dictionary;

// Per-level identity is separate from the game's entityId (usually zero offline).
// Only the host issues IDs. The guest never asks the host to spawn anything.
class MobSync {
 static var ids = new Dictionary(true);
 static var serial = 0;
 static var bound:Map<Int,Dynamic> = new Map();
 static var extras = new Dictionary(true);
 static var retired:Map<Int,Int> = new Map();
 static var failures:Map<Int,Int> = new Map();
 static var epoch = 0;
 static var nativeClass = ~/^export\.monster\.Monster([1-9][0-9]{0,3})$/;

 public static function identify(d:Dynamic):Int {
  if(d==null)return 0;
  if(ids[d]==null)ids[d]=++serial;
  return ids[d];
 }
 public static function reset(){
  ids=new Dictionary(true);extras=new Dictionary(true);serial=0;
  bound=new Map();retired=new Map();failures=new Map();epoch=0;
 }
 static inline function alive(m:Dynamic):Bool {
  return !m.isReadyToDestroy && m.curAction!="dead" && m.getHp()>0;
 }
 static function matches(m:Dynamic,s:Dynamic):Bool {
  return m!=null && Type.getClassName(Type.getClass(m))==s.k &&
   (s.id==0 || m.entityId==s.id) && m.monsterName==s.name;
 }
 static function create(gc:Dynamic,s:Dynamic,log:String->Void):Dynamic {
  if(s.hp<=0 || s.act=="dead" || !nativeClass.match(s.k) ||
     !Math.isFinite(s.x) || !Math.isFinite(s.y) || gc.gameSence==null ||
     !ApplicationDomain.currentDomain.hasDefinition(s.k))return null;
  var key:Int=s.nid;
  if(failures.exists(key) && failures.get(key)>epoch)return null;
  var kind=Std.parseInt(nativeClass.matched(1));
  try{
   var game:Dynamic=ApplicationDomain.currentDomain.getDefinition("my.MainGame");
   var d:Dynamic=game.getInstance().createMonster(kind,s.x,s.y,-1,s.id);
   if(d==null)return null;
   log("MOB restore "+s.k+" nid="+key);
   return d;
  }catch(e:Dynamic){
   failures.set(key,epoch+16);
   log("MOB factory "+s.k+" "+e);
   return null;
  }
 }

 // Mirror the native stop points only after the matching level has loaded.
 // The guest advances neither spawn timers nor the empty-wave countdown.
 public static function gates(gc:Dynamic):Array<Dynamic>{
  var points:Array<Dynamic>=gc.pWorld.getStopPointArray();
  return [for(p in points){i:p.idx,t:p.isSendMonster}];
 }
 public static function applyGates(gc:Dynamic,states:Array<Dynamic>,log:String->Void){
  var points:Array<Dynamic>=gc.pWorld.getStopPointArray();
  var spawns:Array<Dynamic>=gc.pWorld.getMonsterAppearArray();
  var active:Map<Int,Bool>=new Map();
  for(s in states)active.set(s.i,s.t);
  for(p in points.copy()){
   if(active.exists(p.idx)){
    if(active.get(p.idx) && !p.isSendMonster)p.touch();
   }else{
    for(sp in spawns.copy())if(sp.stopPointIdx==p.idx){
     sp.isOver=true;
     if(sp.parent!=null)sp.parent.removeChild(sp);
     spawns.remove(sp);
    }
    p.destroy();
    log("WORLD cleared gate "+p.idx);
   }
  }
 }

 // Full, ordered lists only. Keep established bindings even when same-type
 // monsters cross; pair unbound native spawns by nearest initial position.
 public static function apply(gc:Dynamic,mobs:Array<Dynamic>,states:Array<Dynamic>,
   fix:Dynamic->Dynamic->Bool->Void,log:String->Void):Int {
  epoch++;
  var keep:Map<Int,Dynamic>=new Map();
  var used=new Dictionary(true);
  var present:Map<Int,Bool>=new Map();
  var matched=0;
  for(s in states){
   if(s==null || s.nid==null || s.nid<=0 || present.exists(s.nid))return -1;
   present.set(s.nid,true);
  }
  for(key in bound.keys()){
   var d:Dynamic=bound.get(key);
   if(!present.exists(key)){
    // Never reuse an old-life object for another spawn.
    used[d]=true;
    if(alive(d) && mobs.indexOf(d)>=0)d.destroy();
   }else used[d]=true;
  }
  var created=0;
  for(s in states){
   var key:Int=s.nid;
   var d:Dynamic=bound.get(key);
   var living:Bool=s.hp>0 && s.act!="dead";
   if(d!=null){
    if(!matches(d,s)){log("MOB identity mismatch nid="+key);continue;}
    if(living && !alive(d)){
     // The guest may have already awarded XP/loot. A replacement must not
     // replay this unit's death rewards on receiving the host's death.
     if(d.curAction=="dead" || d.getHp()<=0){
      if(!retired.exists(key))retired.set(key,epoch);
      // Do not respawn a dying guest mob for a one-snapshot timing skew.
      if(epoch-retired.get(key)<3){
       keep.set(key,d);continue;
      }
     }
     d=null;
    }else if(mobs.indexOf(d)<0){
     if(living && alive(d) && d.parent==gc.gameSence)mobs.push(d);
     else {d=null;}
    }
   }else{
    var best=1e30;
    for(m in mobs){
     if(m==null || used[m]==true || !matches(m,s) || (living && !alive(m)))continue;
     var dist=Math.abs(m.x-s.x)+Math.abs(m.y-s.y);
     if(dist<best && (s.id!=0 || dist<360)){d=m;best=dist;}
    }
   }
   if(d==null && living && created<8){
    d=create(gc,s,log);
    if(d!=null)created++;
   }
   if(d==null)continue;
   keep.set(key,d);used[d]=true;extras[d]=0;
   if(!living && retired.exists(key)){
    if(alive(d)){d.destroy();log("MOB retire without second reward nid="+key);}
    matched++;continue;
   }
   if(living && d.parent==null && gc.gameSence!=null){
    gc.gameSence.addChild(d);
   }
   var oldHp:Int=d.getHp();
   if(living && s.maxHp!=null && s.maxHp>0 && s.maxHp!=d.getSHp())d.setSHp(s.maxHp);
   fix(d,s,false);
   if(living){
    if(s.visible!=null && d.visible!=s.visible)d.visible=s.visible;
    if(s.alpha!=null && s.alpha>=0 && s.alpha<=1 && d.alpha!=s.alpha)d.alpha=s.alpha;
    if(s.act!=null && s.act.length>0 && s.act.length<=64 && s.act!=d.curAction)
     d.setAction(s.act);
    if(s.face==0 || s.face==1){
     var clip:Dynamic=d.getBBDC();
     if(clip!=null && clip.getDirect()!=s.face)clip.setDirect(s.face);
    }
    if(d.isBoss && gc.gameInfo!=null && oldHp!=s.hp && d.getSHp()>0 &&
       gc.curStageAndCurLevel.curStage!=13)
     gc.gameInfo.addBossBlood(d.monsterName,100-Math.round(100*s.hp/d.getSHp()));
   }
   matched++;
  }
  bound=keep;
  for(key in retired.keys())if(!present.exists(key))retired.remove(key);
  for(key in failures.keys())if(!present.exists(key))failures.remove(key);
  // Allow transient native spawns to catch up before silently retiring an
  // unbound extra. destroy() removes effects without invoking kill rewards.
  for(m in mobs.copy())if(m!=null && used[m]!=true && alive(m)){
   var missed:Int=extras[m]==null?1:extras[m]+1;
   extras[m]=missed;
   if(missed>=4 && nativeClass.match(Type.getClassName(Type.getClass(m)))){
    m.destroy();log("MOB extra removed");
   }
  }
  return matched;
 }
 #if pairtest
 static var target:Dynamic;
 static var removed=false;
 public static function probe(gc:Dynamic,host:Bool,tick:Int,log:String->Void){
  var mobs:Array<Dynamic>=gc.pWorld.monsterArray;
  if(host && tick==30){
   var game:Dynamic=ApplicationDomain.currentDomain.getDefinition("my.MainGame");
   target=game.getInstance().createMonster(204,600,300);
   log("PROBE boss born");
  }
  if(host && tick==75 && target!=null){
   target.reduceHp(target.getHp(),false);log("PROBE boss kill");
  }
  if(!host && tick>=110 && !removed){
   for(d in mobs)if(d!=null && !d.isBoss && alive(d)){
    log("PROBE remove "+Type.getClassName(Type.getClass(d)));
    d.destroy();mobs.remove(d);removed=true;break;
   }
  }
  if(tick%15==0)log("PROBE "+tick+" "+[for(d in mobs)if(d!=null)Type.getClassName(Type.getClass(d))+":"+d.getHp()+":"+d.curAction+":"+(d.parent!=null)].join(","));
 }
 #end
}
