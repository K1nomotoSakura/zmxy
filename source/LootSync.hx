import flash.display.DisplayObject;
import flash.events.Event;
import flash.system.ApplicationDomain;
import flash.utils.Dictionary;

// Only host pickups may change a guest inventory. Display copies stay out of
// otherList, so FallEquipObj.step cannot perform a second collision pickup.
class LootSync {
 static var gc:Dynamic;
 static var level:DisplayObject;
 static var host:Bool;
 static var log:String->Void;
 static var drawing=false;
 static var ids=new Dictionary(true);
 static var next=0;
 static var views:Map<Int,Dynamic>=new Map();
 static var baseline:Map<String,Array<Int>>=new Map();
 static var dropPos:Map<String,Array<{x:Float,y:Float}>>=new Map();
 static var slots=["zblist","djlist","szlist","plist","jnslist"];
 static var lastTick=-1;
 public static function start(config:Dynamic,isHost:Bool,traceLine:String->Void){
  reset();gc=config;host=isHost;log=traceLine;level=gc.gameSence;
  level.addEventListener(Event.ADDED,added,true,9999);
 }
 public static function reset(){
  if(level!=null)level.removeEventListener(Event.ADDED,added,true);
  for(obj in views){var v:DisplayObject=cast obj;if(v!=null && v.parent!=null)v.parent.removeChild(v);}
  level=null;ids=new Dictionary(true);baseline=new Map();dropPos=new Map();views=new Map();lastTick=-1;active=false;next=0;drawing=false;
 }
 static function added(e:Event){
  var obj:Dynamic=e.target;
  if(drawing || !Std.isOfType(obj,flash.display.Sprite) || Type.getClassName(Type.getClass(obj))!="my.FallEquipObj")return;
  try{
   if(host)track(obj);
   else if(obj.colipse!=null)obj.colipse.x=-100000; // even a same-tick drop cannot be collected
  }catch(err:Dynamic){log("loot add "+err);}
 }
 static function count(player:Dynamic,slot:Int,name:String):Int{
  var total=0;
  var items:Array<Dynamic>=Reflect.getProperty(player,slots[slot]);
  if(items!=null)for(item in items)if(item!=null && item.getFillName()==name)
   total+=slot==1 || slot==4?Std.int(item.getENum()):1;
  return total;
 }
 static function counts(name:String):Array<Int>{
  var out:Array<Int>=[];
  for(hero in [gc.hero1,gc.hero2])for(i in 0...slots.length)
   out.push(hero==null?0:count(hero.getPlayer(),i,name));
  return out;
 }
 static function track(obj:Dynamic){
  var name:String=obj.getEName();
  if(ids[obj]==null){
   ids[obj]=++next;
   if(!dropPos.exists(name))dropPos.set(name,[]);
   dropPos.get(name).push({x:obj.x,y:obj.y});
  }
  if(!baseline.exists(name))baseline.set(name,counts(name));
 }
 static function drop(obj:Dynamic):Bool{
  return obj!=null && Type.getClassName(Type.getClass(obj))=="my.FallEquipObj";
 }
 static var active=false;
 public static function capture(frame:Dynamic){
  try{
   var items:Array<Dynamic>=[];var taken:Array<Dynamic>=[];
   var present:Map<String,Bool>=new Map();var current:Map<String,Array<{x:Float,y:Float}>>=new Map();
   for(obj in (cast gc.otherList:Array<Dynamic>))if(drop(obj)){
    track(obj);var name:String=obj.getEName();present.set(name,true);
    if(!current.exists(name))current.set(name,[]);
    current.get(name).push({x:obj.x,y:obj.y});
    items.push({id:ids[obj],name:name,x:obj.x,y:obj.y,alpha:obj.alpha});
   }
   if(!active && items.length==0 && !baseline.iterator().hasNext())return;
   active=items.length>0;
   for(name in [for(k in baseline.keys())k]){
    var old=baseline.get(name),now=counts(name);
    for(i in 0...now.length)if(frame.paused!=true && now[i]>old[i]){
     // The original pickup is collision-based. Only report a count increase
     // when a real tracked drop was in reach of the intended hero.
     var who=Std.int(i/5);var hero:Dynamic=who==0?gc.hero1:gc.hero2;
     if(hero!=null && near(hero,dropPos.get(name),current.get(name)))
      taken.push({name:name,who:who,slot:i%5,prior:old[i],total:now[i]});
     else log("LOOT unconfirmed count change "+name+" player="+who);
    }
    if(present.exists(name))baseline.set(name,now);else baseline.remove(name);
   }
   dropPos=current;
   frame.drops=items;
   if(taken.length>0){frame.taken=taken;log("LOOT picked "+haxe.Json.stringify(taken));}
  }catch(err:Dynamic){log("loot snapshot "+err);}
 }
 static function near(hero:Dynamic,a:Array<{x:Float,y:Float}>,b:Array<{x:Float,y:Float}>):Bool{
  for(points in [a,b])if(points!=null)for(p in points)
   if(Math.abs(hero.x-p.x)<220 && Math.abs(hero.y-p.y)<220)return true;
  return false;
 }
 static function grant(t:Dynamic):Bool{
  if(t.who!=0 && t.who!=1 || t.slot<0 || t.slot>=slots.length || t.total<=t.prior || t.total-t.prior>999)return false;
  var hero:Dynamic=t.who==0?gc.hero1:gc.hero2;
  var player:Dynamic=hero==null?(t.who==0?gc.player1:gc.player2):hero.getPlayer();
  if(player==null)return false;
  var actual=count(player,t.slot,t.name);
  if(actual==t.total)return true;
  if(actual!=t.prior)return false;
  var arr:Array<Dynamic>=Reflect.getProperty(player,slots[t.slot]);
  if(arr==null || arr.length>=player.getMax() && actual==0)return false;
  if(t.slot==1 || t.slot==4){
   gc.putQhsInBackPack(player,t.name,t.total-t.prior,false,gc.findOneTimeGoodsByFillName(t.name)!=null && gc.findOneTimeGoodsByFillName(t.name)!=false);
  }else{
   if(t.total-actual>8 || arr.length+t.total-actual>player.getMax())return false;
   var grants:Array<Dynamic>=[];
   for(i in actual...Std.int(t.total)){
    var eq:Dynamic=gc.allEquip.findByName(t.name);
    if(eq==null || eq.getFillName()!=t.name)return false;
    grants.push(eq);
   }
   for(eq in grants)arr.push(eq);
  }
  log("LOOT granted "+t.name+" player="+t.who);
  return count(player,t.slot,t.name)==t.total;
 }
 // A result click may discard obsolete physics snapshots. Their confirmed
 // pickup deltas still belong to the current level and must be consumed.
 public static function finishFrame(frame:Dynamic):Bool{
  if(frame.taken==null)return true;
  var ok=true;
  for(t in (cast frame.taken:Array<Dynamic>))if(!grant(t)){log("LOOT DIFF "+t.name);ok=false;}
  return ok;
 }
 public static function apply(frame:Dynamic):Bool{
  if(frame.n<=lastTick)return true;
  lastTick=frame.n;
  var ok=true;
  try{
   var local:Array<Dynamic>=gc.otherList;
   var i=local.length;
   while(i-->0)if(drop(local[i])){
    var obj:Dynamic=local.splice(i,1)[0];
    if(obj.parent!=null)obj.parent.removeChild(obj);
   }
   if(!finishFrame(frame))ok=false;
   if(frame.drops==null)return ok;
   var keep:Map<Int,Bool>=new Map();
   for(d in (cast frame.drops:Array<Dynamic>)){
    var view=views.get(d.id);
    if(view==null){
     var cls:Dynamic=ApplicationDomain.currentDomain.getDefinition("my.FallEquipObj");
     view=Type.createInstance(cls,[{name:d.name,bigtype:"zb",num:1}]);
     drawing=true;gc.gameSence.addChild(view);drawing=false;
     views.set(d.id,view);log("LOOT view "+d.name+" id="+d.id);
    }
    keep.set(d.id,true);view.x=d.x;view.y=d.y;view.alpha=d.alpha;
   }
   for(id in [for(k in views.keys())k])if(!keep.exists(id)){
    var v=views.get(id);if(v.parent!=null)v.parent.removeChild(v);views.remove(id);
   }
  }catch(err:Dynamic){drawing=false;log("LOOT DIFF "+err);return false;}
  return ok;
 }
}
