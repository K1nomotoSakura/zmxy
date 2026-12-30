import flash.Lib;
import flash.display.*;
import flash.events.*;
import flash.net.*;
import flash.system.*;
import flash.text.*;
import haxe.Json;
class Sync {
 static var host:Bool;
 static var test:Bool;
 static var stage:Stage;
 static var endpoint:String;
 static var gc:Dynamic;
 static var scene:DisplayObject;
 static var pending:Array<Dynamic>=[];
 static var queue:Array<Dynamic>=[];
 static var remote:Array<Int>=[]; // retained only for legacy diagnostic builds
 static var remoteSamples:Array<{n:Int,m:Int}>=[]; // TCP-ordered input edges
 static var inputSeq=0;
 static var seenSeq=0;
 static var confirmedSeq=0;
 static var appliedSeq=0;
 static var pendingHost:Array<Int>=[];
 static var hostApplied=0;
 static var hostRaw=0;
 static var criticalMask=(1<<13)|(1<<14)|(1<<15)|(1<<16);
 static var mismatchAt=-1;static var labelRefreshAt=0;
 static var actor:Array<Int>=[65,68,87,83,74,75,76,85,73,79,72,89,32,67,86,66,78];
 static var second:Array<Int>=[37,39,38,40,97,98,99,100,101,102,103,104,96,111,106,109,107];
 static var busy=false;
 static var replay=false;
 static var stopped=false;
 static var tick=0;
 static var local=0;
 static var partner=0;
 // Guest consumes one transition per game tick, independent of the host echo.
 static var preview=true;
 static var shown=0;
 static var inputs:Array<Int>=[];
 static var sent:Array<{seq:Int,time:Int}> = [];
 static var ack=-1;static var ackAt=-10000;
 static var changedAt=-1000;
 static function status(){
  if(stopped || !peerReady)return;
  label.text=host?"P1   /   P2 online":"P2 / P1 online   "+(preview?"FAST":"SYNC")+"   ACK "+(ack<0 || Lib.getTimer()-ackAt>3000?"--":Std.string(ack))+" ms"+(Lib.getTimer()<uiWarningUntil?" | BAG DIFF":"")+(Lib.getTimer()<monsterWarningUntil?" | MOBS DIFF":"")+(Lib.getTimer()<heroWarningUntil?" | HERO DIFF":"")+(Lib.getTimer()<lootWarningUntil?" | LOOT DIFF":"");
  label.width=host?116:(Lib.getTimer()<uiWarningUntil || Lib.getTimer()<monsterWarningUntil || Lib.getTimer()<heroWarningUntil || Lib.getTimer()<lootWarningUntil?620:248);label.alpha=0.65;
 }
 // Frame-bound input samples intentionally coalesce excessively fast taps.
 // Preserve a rising combat edge for one tick even when pressed/released
 // inside a sample, while ensuring obsolete release history cannot replay seconds later.
 static var pressed=0;static var released=0;
 static var lastSample=0;static var lastSampleAt=0;static var remoteLeaseAt=-10000;
 // K is edge-triggered. A press, release and second press must survive a
 // Single polling burst, but a stalled player must not replay seconds of taps.
 static inline var JUMP:Int=1<<5;
 static var jumpEdges:Array<Int>=[];
 static var jumpSamples:Array<{seq:Int,bit:Int}>=[];
 static var arc:Array<{y:Float,vy:Float,count:Int}>=[];
 static var arcSeq=-1;
 static var arcCursor=-1;
 static var arcMisses=0;
 static function cancelArc(){
  arc=[];arcSeq=-1;arcCursor=-1;arcMisses=0;
 }
 static function resetJump(){
  jumpEdges=[];jumpSamples=[];cancelArc();
 }
 static function sendKey(next:Int){
  if(stopped || local==next)return;
  if(scene!=null && ((next^local)&JUMP)!=0){
   if(jumpEdges.length>=6)jumpEdges=[];
   jumpEdges.push(next&JUMP);
  }
  pressed|=next&~local;released|=local&~next;local=next;
  changedAt=Lib.getTimer();
 }
 static function sampleInput(){
  if(host || stopped)return;
  if(scene==null || waitingAt!=0){pressed=released=0;return;}
  var sample=local;
  for(i in 0...13){
   var bit=1<<i;
   var rising=(pressed&bit)!=0,falling=(released&bit)!=0;
   if(rising && falling){
    // Saturate repeated taps to press/release at the game tick rate.
    if((lastSample&bit)==0)sample|=bit;else sample&=~bit;
   }else if(rising && (lastSample&bit)==0){
    sample|=bit;
   }else if(falling && (lastSample&bit)!=0){
    sample&=~bit;
   }
  }
  pressed=0;released=0;
  if(jumpEdges.length>0)sample=(sample&~JUMP)|jumpEdges.shift();
  var jumpChanged=((sample^lastSample)&JUMP)!=0;
  var changed=sample!=lastSample;
  if(changed || sample!=0 && Lib.getTimer()-lastSampleAt>=250){
   lastSample=sample;lastSampleAt=Lib.getTimer();
   var seq=++inputSeq;
   if(preview && jumpChanged){
    if(jumpSamples.length>=6)jumpSamples=[];
    jumpSamples.push({seq:seq,bit:sample&JUMP});
   }
   pending.push({s:seq,m:sample,e:epoch});
   if(scene!=null && changed){
    if(sent.length>=256)sent.shift();
    sent.push({seq:seq,time:Lib.getTimer()});
   }
  }
 }
 static function applyRemote(){
  if(remoteSamples.length==0){
   if(partner!=0 && Lib.getTimer()-remoteLeaseAt>1000){applyKeys(0,second,partner);partner=0;log("remote input lease expired");}
   return;
  }
  var seen=partner, rises=0,falls=0,consumed=0;
  // Acknowledge only samples actually consumed. Preserve up to three
  // press/release pairs for jumping. Other keys keep bounded coalescing.
  var jumpEdge=false;
  for(row in remoteSamples){
   if(((row.m^seen)&JUMP)!=0){
    if(jumpEdge && remoteSamples.length-consumed<=6)break;
    jumpEdge=true;
   }
   rises|=row.m & ~seen;falls|=seen&~row.m;seen=row.m;appliedSeq=row.n;consumed++;
  }
  remoteSamples.splice(0,consumed);
  var next=(seen|(rises&~partner))&~(falls&partner);
  if(next!=seen)remoteSamples.unshift({n:appliedSeq,m:seen});
  applyKeys(next,second,partner);partner=next;
 }
 static var last=0;
 static var packet:Dynamic;
 static var label=new TextField();
 static var retries=0;
 static var retryAt=-1;
 static var uiWarningUntil=0;static var monsterWarningUntil=0;static var monsterDiffAt=-1;
 static var heroWarningUntil=0;static var lootWarningUntil=0;static var lootDiffAt=-1;
 static var heroDiffAt:Array<Int>=[-1,-1];static var guarded:Array<Dynamic>=[];
 static var applyingHostHp=false;
 static function guardLocalHp(evt:Dynamic){
  if(!applyingHostHp && evt.data!=null){
   evt.stopImmediatePropagation();
   if(test && evt.data[0]<=0)log("LIFE local lethal HP suppressed pending host");
  }
 }
 static function guardHeroes(){
  if(host || scene==null)return;
  for(d in [gc.hero1,gc.hero2])if(d!=null && !d.isReadyToDestroy && d.roleProperies!=null && guarded.indexOf(d.roleProperies)<0){
   d.roleProperies.addEventListener("SetHHp",guardLocalHp,false,99999);
   guarded.push(d.roleProperies);
  }
 }
 static function clearHeroGuards(){
  for(props in guarded)props.removeEventListener("SetHHp",guardLocalHp);
  guarded=[];
 }
 static function actorTarget(d:Dynamic):Int{
  if(d==null)return 0;
  if(d==gc.hero1)return 1;if(d==gc.hero2)return 2;
  if(gc.hero1!=null && d==gc.hero1.getPet())return 3;
  if(gc.hero2!=null && d==gc.hero2.getPet())return 4;
  return -1;
 }
 static function targetActor(which:Int):Dynamic{
  switch(which){
   case 0:return null;
   case 1:return gc.hero1;
   case 2:return gc.hero2;
   case 3:return gc.hero1==null?null:gc.hero1.getPet();
   case 4:return gc.hero2==null?null:gc.hero2.getPet();
   default:return null;
  }
 }
 static function resetRetries(){retries=0;retryAt=-1;}
 static var ready=false;static var peerReady=false;static var remoteMenus:Array<Int>=[];
 static function log(x:String)Lib.trace((host?"HOST ":"GUEST ")+x);
 static function main(){
  stage=Lib.current.stage;
  var params=Lib.current.loaderInfo.parameters;
  host=params.role=="host";test=false;
  #if pairtest
  test=params.test!=null;
  #end
  var base="http://"+Lib.current.loaderInfo.url.split("/")[2]+"/";
  endpoint=base+params.token;
  var l=new Loader();Lib.current.addChild(l);
  l.load(new URLRequest(base+"original.swf?q=best"),new LoaderContext(false,ApplicationDomain.currentDomain));
  label.width=380;label.height=20;label.background=true;label.backgroundColor=0x153938;
  label.defaultTextFormat=new TextFormat("_sans",12,0xffffff);label.mouseEnabled=false;
  label.text="Connecting...";Lib.current.addChild(label);
  for(k in ["keyDown","keyUp"]){
   stage.addEventListener(k,key,false,99999);stage.addEventListener(k,key,true,99999);
  }
  stage.addEventListener("deactivate",function(_){
   if(host){hostRaw=0;local=0;if(scene!=null)pendingHost.push(0);if(scene!=null)applyKeys(0,actor,hostApplied);hostApplied=0;}
   else {
    resetJump();pressed=released=0;hostRaw=0;local=0;
    // A minimized/deactivated Ruffle window may stop dispatching frame events
    // altogether. Send release immediately, rather than waiting for sampling.
    lastSample=0;
    if(scene!=null && !stopped){
     var seq=++inputSeq;pending.push({s:seq,m:0,e:epoch});sent.push({seq:seq,time:Lib.getTimer()});
     applyKeys(0,second,shown);shown=0;
     if(!busy)poll();
    }
   }
  });
  stage.addEventListener("click",clicked,true,99999);
  stage.addEventListener("enterFrame",step,false,99999);
  #if pairtest
  if(test)autoStart();
  #end
 }
 static function key(e:KeyboardEvent){
  if(replay)return;
  if(!host && e.keyCode==119){
   e.stopImmediatePropagation();
   if(e.type=="keyUp" && !stopped){
    resetJump();preview=!preview;inputs=[];changedAt=-1000;status();
   }
   return;
  }
  var i=actor.indexOf(e.keyCode);
  if(i<0)i=second.indexOf(e.keyCode);
  if(i<0)return;
  if(host){
   if(actor.indexOf(e.keyCode)>=0 && (criticalMask&(1<<i))==0){
    var next=e.type=="keyDown"?local|(1<<i):local&~(1<<i);
    if(next!=local){local=next;
     if(scene!=null && pendingHost.length<128)pendingHost.push(next);
     hostApplied=next;
    }
   }
   return;
  }
  // Guest inventory/skill/pet shortcuts are never locally predicted.
  // Existing UI ownership stays with the host, but this request may open
  // the guest player's panel on both peers.
  if((criticalMask&(1<<i))!=0){
   e.stopImmediatePropagation();
   if(e.type=="keyDown" && (hostRaw&(1<<i))==0){hostRaw|=1<<i;if(scene!=null && waitingAt==0)pending.push({ui:i,e:epoch});}
   else if(e.type=="keyUp")hostRaw&=~(1<<i);
   return;
  }
  e.stopImmediatePropagation();
  var next=e.type=="keyDown"?local|(1<<i):local&~(1<<i);
  if(next!=local)sendKey(next);
 }
 static function applyKeys(value:Int,keys:Array<Int>,old:Int){
  replay=true;
  try{
   for(i in 0...keys.length)if(((value^old)&(1<<i))!=0)
    stage.dispatchEvent(new KeyboardEvent((value&(1<<i))!=0?"keyDown":"keyUp",true,false,0,keys[i]));
  }catch(e:Dynamic){replay=false;throw e;}
  replay=false;
 }
 static function type(d:DisplayObject):String{
  try{return Type.getClassName(Type.getClass(d));}catch(e:Dynamic){return "";}
 }
 static function find(d:DisplayObject,n:String):Dynamic{
  if(type(d)==n)return d;
  if(Std.isOfType(d,DisplayObjectContainer)){
   var a:DisplayObjectContainer=cast d;
   for(i in 0...a.numChildren){var r=find(a.getChildAt(i),n);if(r!=null)return r;}
  }
  return null;
 }
 static function clicked(e:MouseEvent){
  // Synthetic clicks from the game initialize and refresh its UI locally.
  // In Ruffle such events may bubble, but their omitted coordinates are NaN.
  // The host's explicit C shortcut is the sole inventory button exception:
  // capture its resulting btn_bb click instead of forwarding the key mask.
  if(replay)return;
  var direct=e.bubbles && Math.isFinite(e.localX) && Math.isFinite(e.localY);
  if(!host){if(direct)e.stopImmediatePropagation();return;}
  if(!direct && ["btn_bb","btn_study","btn_cw"].indexOf(e.target.name)<0)return;
  var d:DisplayObject=cast e.target;
  if(d.stage==null)return;
  var path:Array<Dynamic>=[];
  var bagPath:Array<Dynamic>=null;
  var bagRole=-1;
  while(d!=stage && d.parent!=null){
   var kind=type(d);
   var row:Array<Dynamic>=[d.name,d.parent.getChildIndex(d),kind];
   if(kind=="export.pack.BackPack"){
    var bag:Dynamic=d;bagPath=path.copy();bagRole=bag.getUser().getControlPlayer();
   }else if(kind=="export.pack.PackThings"){
    row.push(d.x);row.push(d.y);row.push(itemIdentity(d));
   }
   path.unshift(row);
   d=d.parent;
  }
  var msg:Dynamic={path:path,x:direct?e.localX:0,y:direct?e.localY:0};
  if(gc!=null && gc.gameInfo!=null && ["btn_bb","btn_study","btn_cw"].indexOf(e.target.name)>=0){
   for(i in 1...3){
    var hero=Reflect.getProperty(gc,"hero"+i);
    if(hero!=null){
     var ri:Dynamic=gc.gameInfo.getRoleInfoByPlayer(hero.getPlayer());
     if(ri!=null && Reflect.getProperty(ri,e.target.name)==e.target){msg.roleMenu=i;msg.menuName=e.target.name;if(e.target.name=="btn_bb")msg.bagOpen=i;break;}
    }
   }
  }
  if(!direct && msg.roleMenu==null)return;
  if(bagPath!=null){
   msg.bagPath=bagPath;msg.bagRole=bagRole;
   if(scene!=null && gc.curStageAndCurLevel!=null){
    msg.bagArea=gc.curStageAndCurLevel.curStage;msg.bagPart=gc.curStageAndCurLevel.curLevel;
   }
  }
  if(path.length>=2 &&
     (path[path.length-2][2]=="export.win.GameWin" &&
      (e.target.name=="nextStageButton" || e.target.name=="backTochooseButton") ||
      path[path.length-2][2]=="export.lose.GameFail" &&
      (e.target.name=="rePlayButton" || e.target.name=="backTochooseButton"))){
   msg.result=e.target.name;msg.resultKind=path[path.length-2][2];msg.resultEpoch=epoch;
   msg.area=gc.curStageAndCurLevel.curStage;
   msg.part=gc.curStageAndCurLevel.curLevel;
  }
  pending.push(msg);
  log("click "+e.target.name);
 }
 // Verify a populated backpack cell refers to the same item on both peers.
 static function itemIdentity(d:DisplayObject):String{
  var item:Dynamic=find(d,"export.pack.ShowObj");
  if(item==null)return "";
  var v=item.getMyEquipObj();
  return v==null?"":v.getFillName()+"|"+v.getbackpackid()+"|"+v.getENum();
 }
 static function playClick(p:Dynamic):Bool{
  var d:DisplayObject=stage;
  var path:Array<Dynamic>=p.path;
  var inBag=p.bagPath!=null;
  if(p.roleMenu!=null || p.bagOpen!=null){
   if(gc==null || gc.gameInfo==null)return false;
   var hero=Reflect.getProperty(gc,"hero"+(p.roleMenu!=null?p.roleMenu:p.bagOpen));
   if(hero==null)return false;
   var ri:Dynamic=gc.gameInfo.getRoleInfoByPlayer(hero.getPlayer());
   var name=p.menuName!=null?p.menuName:"btn_bb";
   if(["btn_bb","btn_study","btn_cw"].indexOf(name)<0 || ri==null)return false;
   var button:DisplayObject=Reflect.getProperty(ri,name);
   if(button==null || !button.visible || button.stage!=stage)return false;
   d=button;path=[];
  }
  if(inBag){
   if(p.bagArea!=null && (scene==null || gc.curStageAndCurLevel==null ||
      gc.curStageAndCurLevel.curStage!=p.bagArea || gc.curStageAndCurLevel.curLevel!=p.bagPart))return false;
   var bag:Dynamic=find(stage,"export.pack.BackPack");
   if(bag==null || !bag.visible || bag.getUser().getControlPlayer()!=p.bagRole)return false;
   d=bag;path=p.bagPath;
  }
  for(row in path){
   if(!Std.isOfType(d,DisplayObjectContainer))return false;
   var parent:DisplayObjectContainer=cast d;
   var name:String=row[0];
   var child:DisplayObject=null;
   if(inBag && row[2]=="export.pack.PackThings"){
    for(i in 0...parent.numChildren){
     var candidate=parent.getChildAt(i);
     if(type(candidate)==row[2] && candidate.x==row[3] && candidate.y==row[4] &&
        itemIdentity(candidate)==row[5]){child=candidate;break;}
    }
   }else if(inBag && row[2]=="export.pack.BackPackElement"){
    child=find(parent,"export.pack.BackPackElement");
   }else if(inBag && StringTools.startsWith(name,"instance")){
    // Auto-generated instance names differ between the two Flash players.
    if(row[1]>=0 && row[1]<parent.numChildren)child=parent.getChildAt(row[1]);
   }else{
    child=parent.getChildByName(name);
    if(child==null && StringTools.startsWith(name,"instance") && row[1]<parent.numChildren)child=parent.getChildAt(row[1]);
   }
   if(child==null || type(child)!=row[2] || !child.visible)return false;
   d=child;
  }
  replay=true;
  try{d.dispatchEvent(new MouseEvent("click",true,false,p.x,p.y));}
  catch(e:Dynamic){replay=false;throw e;}
  replay=false;
  log("click "+d.name);
  return true;
 }
 // A completed scene no longer consumes its frames. The ordered result command
 // separates those frames from the next scene, even when both arrive together.
 static var decisions:Array<Dynamic>=[];
 static function playResult(){
  var msg=decisions[0];
  if(msg.resultEpoch!=epoch)return;
  var kind:String=msg.resultKind;
  if(kind!="export.win.GameWin" && kind!="export.lose.GameFail")return;
  if(gc==null || gc.curStageAndCurLevel==null)return;
  var here=gc.curStageAndCurLevel;
  if(here.curStage!=msg.area || here.curLevel!=msg.part)return;
  var win:Dynamic=find(stage,kind);
  if(win==null || !win.visible){
   // A predicted hero may have missed the door on the frame the host entered.
   // Recover only on a confirmed win after consuming the entire combat stream.
   if(kind=="export.win.GameWin" && (msg.result=="nextStageButton" || msg.result=="backTochooseButton") &&
      queue[0]==msg && scene!=null && waitingAt==0 && !gc.isLevelClear &&
      Lib.getTimer()-msg.resultSince>=1200 && msg.recovered!=true &&
      find(stage,"export.lose.GameFail")==null && gc.keyboardControl!=null){
    var main:Dynamic=ApplicationDomain.currentDomain.getDefinition("my.MainGame");
    msg.recovered=true;
    gc.isLevelClear=true;gc.keyboardControl.destroy();
    gc.eventManger.dispatchEvent(new Event("LevelVictor"));
    main.getInstance().levelClear();
    log("WORLD confirmed win recovered "+epoch);
   }
   return;
  }
  var button:DisplayObject;
  switch(msg.result){
   case "nextStageButton":if(kind!="export.win.GameWin")return;button=win.nextStageButton;
   case "rePlayButton":if(kind!="export.lose.GameFail")return;button=win.rePlayButton;
   case "backTochooseButton":button=win.backTochooseButton;
   default:return;
  }
  if(button==null || !button.visible || button.stage!=stage || !button.hasEventListener("click"))return;
  var index=queue.indexOf(msg);
  if(index<0)return;
  // Never discard a confirmed pickup when skipping old physics frames at
  // the result boundary. Do not render or rerun the old level.
  try{
   for(i in 0...index)if(queue[i].n!=null && queue[i].epoch==epoch && !LootSync.finishFrame(queue[i])){
    lootWarningUntil=Lib.getTimer()+3000;status();log("result pickup mismatch");fail();return;
   }
  }catch(e:Dynamic){log("result pickup mismatch "+e);fail();return;}
  queue.splice(0,index+1);
  decisions.shift();resetRetries();
  log("result "+msg.result+" discarded="+index+" remaining="+queue.length);
  replay=true;
  try{button.dispatchEvent(new MouseEvent("click",true,false,msg.x,msg.y));}
  catch(e:Dynamic){replay=false;throw e;}
  replay=false;
 }
 // Both ends attach once per level, including a retry of the same map.
 static var epoch=0;
 static var remoteEpoch=0;
 static var remoteArea=-1;
 static var remotePart=-1;
 static var waitingAt=0;
 static function beginLevel(){
  LootSync.start(gc,host,log);epoch++;waitingAt=Lib.getTimer();
  var c=gc.curStageAndCurLevel;
  if(!host)pending.push({loaded:epoch,area:c.curStage,part:c.curLevel});
  log("LOAD "+epoch+" area="+c.curStage+" part="+c.curLevel);
 }
 static function waitLevel():Bool{
  if(waitingAt==0)return false;
  var c=gc.curStageAndCurLevel;
  if(host && remoteEpoch==epoch && remoteArea==c.curStage && remotePart==c.curLevel ||
     !host && queue.length>0 && queue[0].n!=null && queue[0].epoch==epoch && queue[0].area==c.curStage && queue[0].part==c.curLevel){
   log("READY "+epoch);waitingAt=0;status();return false;
  }
  if(Lib.getTimer()-waitingAt>30000){
   fail();label.width=350;label.text="Level mismatch / timeout - restart room";
  }else{
   label.width=280;label.text="Loading - waiting for partner...";
   if(!busy && !stopped)poll();
  }
  return true;
 }
 static var level:DisplayObject;
 static function detach(e:Event=null){
  if(e!=null && e.target!=level)return;
  if(level!=null)level.removeEventListener(Event.REMOVED,detach);
  if(scene!=null){
   scene.removeEventListener("enterFrame",before);
   scene.removeEventListener("enterFrame",after);
  }
  waitingAt=0;resetJump();MobSync.reset();LootSync.reset();clearHeroGuards();scene=null;level=null;packet=null;
  heroDiffAt=[-1,-1];heroWarningUntil=0;lootDiffAt=-1;lootWarningUntil=0;
  last=partner=local=shown=0;remote=[];inputs=[];sent=[];changedAt=-1000;
  pressed=released=0;hostRaw=0;hostApplied=0;remoteLeaseAt=-10000;mismatchAt=-1;pendingHost=[];remoteSamples=[];remoteMenus=[];monsterDiffAt=-1;monsterWarningUntil=0;
  if(!host){lastSample=0;pending.push({s:++inputSeq,m:0,e:epoch});}
  else appliedSeq=seenSeq;
  log("scene detached");
 }
 static function step(_:Event){
  try{
   if(!host){
    sampleInput();
    if(peerReady && Lib.getTimer()-labelRefreshAt>250){labelRefreshAt=Lib.getTimer();status();}
   }
   if(gc==null && ApplicationDomain.currentDomain.hasDefinition("config.Config")){
    var c:Dynamic=ApplicationDomain.currentDomain.getDefinition("config.Config");gc=c.getInstance();
   }
   if(!ready && gc!=null && find(stage,"export.GameMenu")!=null)ready=true;
   if(level!=null && (gc.gameSence!=level || level.parent!=scene))detach();
   if(gc!=null && gc.gameSence!=null && gc.gameSence.parent!=null && scene!=gc.gameSence.parent){
    var next:DisplayObject=gc.gameSence.parent;
    if(next.hasEventListener("enterFrame")){
     level=gc.gameSence;
     level.addEventListener(Event.REMOVED,detach,false,99999);
     scene=next;scene.addEventListener("enterFrame",before,false,9000);scene.addEventListener("enterFrame",after,false,-9000);
     beginLevel();log("scene attached");
    }
   }
   if(stopped)return;
   guardHeroes();
   if(host && waitingAt==0 && remoteMenus.length>0){
    var which=remoteMenus.shift();
    if(scene!=null && gc.hero2!=null && gc.gameInfo!=null && !gc.hero2.isDead()){
     var ri:Dynamic=gc.gameInfo.getRoleInfoByPlayer(gc.hero2.getPlayer());
     if(ri!=null){
      var name=which==14?"btn_study":which==15?"btn_cw":"btn_bb";
      var button:DisplayObject=Reflect.getProperty(ri,name);
      if(button!=null && button.visible && button.stage==stage)
       button.dispatchEvent(new MouseEvent("click",true,false,1,1));
     }
    }
   }
   if(!host && scene!=null){
    while(queue.length>0 && queue[0].n!=null && queue[0].epoch<epoch)queue.shift();
   }
   if(!host && decisions.length>0){
    // A result click is a reliable stage boundary, never let later frames or
    // generic click retries silently carry it into a different level.
    if(Lib.getTimer()-decisions[0].resultSince>15000){log("result panel mismatch");fail();return;}
    playResult();
   }
   var clickBudget=4;
   while(!host && clickBudget-->0 && queue.length>0 && queue[0].path!=null && queue[0].result==null){
    var msg=queue[0];
    // If the game throws during a replay do not repeatedly click a partially
    // applied inventory mutation; report divergence and continue the stream.
    var played=false;
    try{played=playClick(msg);}
    catch(e:Dynamic){
     log("click failed "+e);queue.shift();resetRetries();
     if(msg.bagPath!=null || msg.bagOpen!=null || msg.roleMenu!=null){uiWarningUntil=Lib.getTimer()+8000;status();}
     else{log("critical UI replay failure");fail();return;}
     continue;
    }
    if(played){queue.shift();resetRetries();continue;}
    if(retryAt<0)retryAt=Lib.getTimer();
    retries++;
    // On an open backpack the layout should already exist. Allow longer for first load.
    var bagCommand=msg.bagPath!=null || msg.bagOpen!=null;
    var bagLimit=bagCommand && find(stage,"export.pack.BackPack")!=null?350:1500;
    if(bagCommand?Lib.getTimer()-retryAt>=bagLimit:retries>120){
     log("unmatched click "+Json.stringify(msg));queue.shift();resetRetries();
     if(bagCommand){uiWarningUntil=Lib.getTimer()+8000;status();}
     continue;
    }
    break;
   }
   if(!busy && !stopped && (!host || scene==null || pending.length>0 || Lib.getTimer()-lastPoll>450))poll();
  }catch(e:Dynamic){log("step "+e);}
 }
 static var lastPoll=0;
 static function poll(){
  lastPoll=Lib.getTimer();
  var req=new URLRequest(endpoint);req.method=URLRequestMethod.POST;
  req.contentType="text/plain";
  req.data=Json.stringify({proto:180,ready:ready,items:pending});
  pending=[];busy=true;
  var loader=new URLLoader();
  loader.addEventListener("complete",function(_){
   busy=false;
   try{
    var result:Array<Dynamic>=Json.parse(loader.data);
    if(result==null){fail();return;}
    for(row in result){
     if(row.ready || row.items.length>0){
      if(row.proto!=180){log("version mismatch");fail();label.text="Version mismatch - update both";return;}
      peerReady=true;status();
     }
     var items:Array<Dynamic>=row.items;
     for(obj in items)if(host){
      if(obj!=null && obj.loaded!=null && Std.isOfType(obj.loaded,Int) && obj.loaded>remoteEpoch && obj.loaded<=epoch+1){
       remoteEpoch=obj.loaded;remoteArea=obj.area;remotePart=obj.part;remoteSamples=[];remoteMenus=[];
      }else if(obj!=null && obj.s!=null && Std.isOfType(obj.s,Int) && obj.s>seenSeq && obj.e==epoch && remoteEpoch==epoch &&
         Std.isOfType(obj.m,Int) && obj.m>=0 && obj.m<8192){
       seenSeq=obj.s;remoteLeaseAt=Lib.getTimer();remoteSamples.push({n:obj.s,m:obj.m});
      }else if(obj!=null && obj.ui!=null && obj.e==epoch && remoteEpoch==epoch && (obj.ui==13 || obj.ui==14 || obj.ui==15 || obj.ui==16)){
       if(remoteMenus.length<16)remoteMenus.push(obj.ui);else{log("UI request overflow");fail();return;}
      }
     }else{
      queue.push(obj);
      if(obj.result!=null){obj.resultSince=Lib.getTimer();decisions.push(obj);}
     }
    }
    if(pending.length>0 && !stopped)poll();
   }catch(e:Dynamic){log("parse "+e);fail();}
  });
  loader.addEventListener("ioError",function(_){fail();});
  loader.addEventListener("securityError",function(_){fail();});
  loader.load(req);
 }
 static function fail(){
  stopped=true;busy=false;label.width=230;label.text="Disconnected - restart room";
  log("offline");remote=[];remoteMenus=[];remoteSamples=[];pressed=released=0;local=0;
  if(scene!=null){if(host)applyKeys(0,second,partner);else applyKeys(0,second,shown);}
  partner=shown=0;
 }
 static function before(e:Event){
  if(stopped){e.stopImmediatePropagation();return;}
  if(waitLevel()){e.stopImmediatePropagation();return;}
  guardHeroes();
  if(host){
   applyRemote();
  }else{
   if(queue.length==0 || queue[0].path!=null || queue[0].epoch!=epoch){e.stopImmediatePropagation();return;}
   // Keep queue order across UI commands; drain bounded batches of paused
   // snapshots without executing physics. After a stall catch up at at most
   // four confirmed logical ticks per display frame, not an unbounded loop.
   var extra=queue.length>12?3:1;
   while(extra-->0 && scene!=null && queue.length>1 &&
      queue[0].path==null && queue[1].path==null && queue[1].epoch==epoch && !gc.isFramePk){
    var paused=queue[0].paused==true;
    if(gc.isStopGame && !paused)break;
    var c:Dynamic=ApplicationDomain.currentDomain.getDefinition("my.MainGame");
    var game:Dynamic=c.getInstance();
    if(game==null)break;
    accept();
    if(!paused && !gc.isStopGame && !gc.isFramePk)game.renderGame();
    after(null);
   }
   if(scene==null || queue.length==0 || queue[0].path!=null || queue[0].epoch!=epoch){e.stopImmediatePropagation();return;}
   // Do not advance the local world during a host-paused frame.
   var paused=queue[0].paused==true;
   if(gc.isStopGame && !paused){
    if(mismatchAt<0)mismatchAt=Lib.getTimer();
    if(Lib.getTimer()-mismatchAt>1200){log("pause mismatch");fail();e.stopImmediatePropagation();return;}
   }else mismatchAt=-1;
   accept();
   if(paused && !gc.isStopGame){
    after(null);
    e.stopImmediatePropagation();
   }
  }
 }
 static function accept(){
  packet=queue.shift();
  if(packet.ae!=null){
   var edges:Array<Int>=packet.ae;
   for(mask in edges){applyKeys(mask,actor,last);last=mask;}
  }
  applyKeys(packet.a,actor,last);last=packet.a;
  if(packet.ackSeq!=null && packet.ackSeq>confirmedSeq){
   confirmedSeq=packet.ackSeq;
   while(sent.length>0 && sent[0].seq<=confirmedSeq){
    var entry=sent.shift();
    if(entry.seq==confirmedSeq){
     var elapsed=Lib.getTimer()-entry.time;
     ack=ack<0 || Lib.getTimer()-ackAt>3000?elapsed:Math.round((ack*3+elapsed)/4);ackAt=Lib.getTimer();
     if(test)log("ACK "+elapsed);
     status();
    }
   }
  }
  partner=packet.b;
  // FAST keeps a one-sample local pulse rather than replaying an unlimited
  // backlog of obsolete transitions; SYNC applies host's latest state.
  var next:Int=preview?lastSample:partner;
  if(preview && jumpSamples.length>0){
   var edge=jumpSamples.shift();
   next=(next&~JUMP)|edge.bit;
   if(edge.bit!=0 && (shown&JUMP)==0 && !packet.paused){
    cancelArc();arcSeq=edge.seq;
   }
  }
  applyKeys(next,second,shown);shown=next;
 }
 static function snap(d:Dynamic,hero:Bool):Dynamic{
  if(d==null)return null;
  var s:Dynamic={x:d.x,y:d.y,vx:d.speed.x,vy:d.speed.y,k:type(d)};
  if(hero){s.jumps=d.getJumpCount();s.act=d.curAction;s.hp=d.roleProperies.getHHP();s.mp=d.roleProperies.getMMP();s.dead=d.isAlreadyDead || d.isReadyToDestroy && s.hp<=0;
   var user=d.getPlayer();if(user!=null){
    s.bagua=user.isRealiveByBagua;
    var item=user.getCurEquipByType("zbsp");s.reviveItem=item==null?"":item.getFillName();
   }
  }
  else {s.nid=MobSync.identify(d);s.maxHp=d.getSHp();s.visible=d.visible;s.alpha=d.alpha;
   var clip=d.getBBDC();if(clip!=null)s.face=clip.getDirect();
   s.hp=d.getHp();s.id=d.entityId;s.boss=d.isBoss;s.act=d.curAction;s.name=d.monsterName;
   if(s.hp<=0 && s.act=="dead")s.src=actorTarget(d.getCurAttackTarget());
  }
  return s;
 }
 // Match the delayed host jump to the local tick that produced the same
 // input, not to the current altitude. Native collision and attack logic
 // keeps running once; never replay its damage, sound or pickup callbacks.
 static function retainArc(d:Dynamic,s:Dynamic):Bool{
  if(arcSeq<0)return false;
  if(!preview || s.jumps==null || s.hp<=0 || s.hp<d.roleProperies.getHHP() ||
     s.act=="hurt" || d.curAction=="hurt" || d.curAction=="dead" ||
     Math.abs(d.x-s.x)>180 || arc.length>=96){
   cancelArc();return false;
  }
  var count:Int=d.getJumpCount();
  if(packet.paused==true)return true;
  arc.push({y:d.y,vy:d.speed.y,count:count});
  if(confirmedSeq<arcSeq){
   if(arc.length<=18)return true;
   cancelArc();return false;
  }
  // Frame skew near a platform or a denied jump must not override
  // an authoritative landing indefinitely.
  var prior=arc[++arcCursor];
  if(count==0 && s.jumps==0 && arcCursor>1){cancelArc();return false;}
  var divergence=Math.abs(prior.y-s.y)>54 || Math.abs(prior.vy-s.vy)>9 || prior.count!=s.jumps;
  arcMisses=divergence?arcMisses+1:0;
  if(arcMisses>3){cancelArc();return false;}
  return true;
 }
 static function fix(d:Dynamic,s:Dynamic,hero:Bool){
  if(s==null || d==null || type(d)!=s.k)return;
  if(hero){
   var index=d==gc.hero2?1:0;
   if(s.dead==true){
    if(index==1)cancelArc();
    heroDiffAt[index]=-1;
    if(!d.isAlreadyDead && !d.isReadyToDestroy){
     var c:Dynamic=ApplicationDomain.currentDomain.getDefinition("event.CommonEvent");
     // Drive the original definitive death path only after the host commits it.
     // Do not replay a guessed damage amount that might consume a life item.
     d.x=s.x;d.y=s.y;
     applyingHostHp=true;
     try{d.roleProperies.dispatchEvent(Type.createInstance(c,["SetHHp",[0]]));}
     catch(e:Dynamic){applyingHostHp=false;throw e;}
     applyingHostHp=false;
     d.isAlreadyDead=true;d.destroy();
     gc.eventManger.dispatchEvent(Type.createInstance(c,["heroDead",d]));
     if(test)log("LIFE authoritative hero death "+index);
    }
    return;
   }
   // An already destroyed local hero cannot safely be revived by setting HP.
   // Warn instead of synthesizing an inventory item, hero or life.
   if(d.isAlreadyDead || d.isReadyToDestroy){
    if(heroDiffAt[index]<0)heroDiffAt[index]=Lib.getTimer();
    if(Lib.getTimer()-heroDiffAt[index]>800){heroWarningUntil=Lib.getTimer()+3000;status();}
    return;
   }
   var user=d.getPlayer();
   var localReviveItem="";
   if(user!=null){
    if(s.bagua!=null && user.isRealiveByBagua!=s.bagua){
     user.isRealiveByBagua=s.bagua;
     if(test)log("LIFE bagua revival state "+index+"="+s.bagua);
    }
    var item=user.getCurEquipByType("zbsp");
    localReviveItem=item==null?"":item.getFillName();
   }
   if(s.reviveItem!=null && s.reviveItem!=localReviveItem &&
       (["shsjt","clj","psdclj"].indexOf(s.reviveItem)>=0 || ["shsjt","clj","psdclj"].indexOf(localReviveItem)>=0)){
    if(heroDiffAt[index]<0)heroDiffAt[index]=Lib.getTimer();
    if(Lib.getTimer()-heroDiffAt[index]>800){
     if(Lib.getTimer()>heroWarningUntil)log("HERO DIFF revival equipment state");
     heroWarningUntil=Lib.getTimer()+3000;status();
    }
   }else heroDiffAt[index]=-1;
  }else if(s.hp<=0 && s.act=="dead"){
   if(d.curAction!="dead" && !d.isReadyToDestroy){
    d.x=s.x;d.y=s.y;d.speed.x=s.vx;d.speed.y=s.vy;
    // Match the actual host XP recipient, not a different guest attack target.
    var target=targetActor(s.src==null?-1:s.src);
    if(s.src==0 || target!=null){
     d.setCurAttackTarget(target);
     if(d.getCurAttackTarget()==target){d.setHp(0);d.reduceHp(0,false);}
    }
    // If a target cannot be mapped, still use the original dying animation,
    // without inventing experience or replaying speculative damage.
    if(d.curAction!="dead"){d.setHp(s.hp);d.setAction("dead");}
    if(test)log("LIFE native monster death "+s.k);
   }
   return;
  }else if(d.isReadyToDestroy || d.curAction=="dead"){
   // A different guest result cannot be undone by changing corpse HP.
   // The population diagnostic will expose the mismatch.
   return;
  }
  var delta=Math.abs(d.x-s.x)+Math.abs(d.y-s.y);
  // Only preview P2. Damage, death, large errors and resource totals stay authoritative.
  var air=hero && d==gc.hero2 && retainArc(d,s);
  var predict=air || hero && d==gc.hero2 && preview && delta<96 && s.hp>0 &&
   s.hp>=d.roleProperies.getHHP() && s.act!="hurt" && d.curAction!="dead" &&
   ((Lib.getTimer()-changedAt<500 && (sent.length>0 || inputs.length>0)) ||
    (shown & 3)!=0 && shown==partner && d.curAction=="walk" && s.act=="walk" && Math.abs(d.y-s.y)<2);
  if(!predict && hero && d.curAction!=s.act && s.hp>0 && d.curAction!="dead"){
   switch(s.act){
    case "wait","wait2","walk","hurt","jump1","jump2","jump3","hit1": d.setAction(s.act);
    default:
   }
  }
  if(!predict){d.x=s.x;d.y=s.y;d.speed.x=s.vx;d.speed.y=s.vy;}
  if(hero){
   if(!predict && s.jumps!=null && d.getJumpCount()!=s.jumps)d.setJumpCount(s.jumps);
   if(test && !predict && delta>=30)log("corrected "+delta+" to "+d.x);
   var c:Dynamic=ApplicationDomain.currentDomain.getDefinition("event.CommonEvent");
   var props=d.roleProperies;
   if(props.getHHP()!=s.hp){
    applyingHostHp=true;
    try{props.dispatchEvent(Type.createInstance(c,["SetHHp",[s.hp]]));}
    catch(e:Dynamic){applyingHostHp=false;throw e;}
    applyingHostHp=false;
   }
   if(props.getMMP()!=s.mp)props.dispatchEvent(Type.createInstance(c,["SetMMp",[s.mp]]));
  }else if(d.getHp()!=s.hp){
   var damage=d.getHp()-s.hp;
   d.setHp(s.hp);
   if(damage>0 && s.hp>0){
    d.reduceHp(0,false);
    d.addMonHurtMc(damage,false);
   }
  }
 }
 static var lastMonsterWarning=-10000;
 static function syncMonsters(mobs:Array<Dynamic>,states:Array<Dynamic>){
  if(states==null)return;
  var matched=MobSync.apply(gc,mobs,states,fix,log);
  var populationMismatch=matched!=states.length || matched!=mobs.length;
  if(populationMismatch){
   if(monsterDiffAt<0)monsterDiffAt=Lib.getTimer();
   if(Lib.getTimer()-monsterDiffAt>1200){
    monsterWarningUntil=Lib.getTimer()+3000;status();
    if(Lib.getTimer()-lastMonsterWarning>1000){
     lastMonsterWarning=Lib.getTimer();log("MOBS DIFF host="+states.length+" guest="+mobs.length+" matched="+matched);
    }
   }
  }else{monsterDiffAt=-1;monsterWarningUntil=0;}
 }
 static function after(_:Event){
  if(stopped || waitingAt!=0)return;
  try{
   var mobs:Array<Dynamic>=gc.pWorld.monsterArray;
   if(host){
    var a:Dynamic={epoch:epoch,area:gc.curStageAndCurLevel.curStage,part:gc.curStageAndCurLevel.curLevel,n:++tick,a:local,ae:pendingHost,b:partner,ackSeq:appliedSeq,paused:gc.isStopGame,h1:snap(gc.hero1,true),h2:snap(gc.hero2,true)};
    pendingHost=[];
    if(mobs!=null)a.m=[for(m in mobs)if(m!=null)snap(m,false)];
    if(gc.hero1!=null)a.gates=MobSync.gates(gc);
    LootSync.capture(a);
    pending.push(a);if(!busy && !stopped)poll();
   }else if(packet!=null){
    tick=packet.n;
    if(test && tick==72 && gc.hero2!=null)gc.hero2.x+=100;
    fix(gc.hero1,packet.h1,true);fix(gc.hero2,packet.h2,true);
    if(packet.m!=null && mobs!=null)syncMonsters(mobs,packet.m);
    if(packet.gates!=null && gc.hero1!=null)MobSync.applyGates(gc,packet.gates,log);
    if(!LootSync.apply(packet)){lootWarningUntil=Lib.getTimer()+3000;status();}
    packet=null;
   }
   if(test && tick%12==0 && gc.hero2!=null)log("tick="+tick+" pos="+gc.hero2.x+" action="+gc.hero2.curAction+" keys="+partner+" hp="+gc.hero2.roleProperies.getHHP()+" p1="+gc.hero1.x+" q="+queue.length);
  }catch(e:Dynamic){log("after "+e);}
 }
 #if pairtest
 static function click(d:Dynamic){d.dispatchEvent(new MouseEvent("click",true,false,1,1));}
 static function autoStart(){
  var timer=new flash.utils.Timer(450);
  var state=0;
  timer.addEventListener("timer",function(_){
   if(!host){
    if(tick>24 && state==0){state++;stage.dispatchEvent(new KeyboardEvent("keyDown",true,false,0,68));}
    else if(state==1){state++;stage.dispatchEvent(new KeyboardEvent("keyUp",true,false,0,68));stage.dispatchEvent(new KeyboardEvent("keyDown",true,false,0,74));}
    else if(state==2){state++;stage.dispatchEvent(new KeyboardEvent("keyUp",true,false,0,74));}
    return;
   }
   if(label.text.indexOf("online")<0)return;
   var m=find(stage,"export.GameMenu");
   if(state==0 && m!=null && Lib.current.loaderInfo.parameters.test=="2"){click(m.continueGame);state=3;return;}
   if(state==0 && m!=null){click(m.newGame);state++;return;}
   if(state==1 && m!=null && m.doubleGame.visible){click(m.doubleGame);state++;return;}
   var sr=find(stage,"export.SelectRole");
   if(state==2 && sr!=null){click(sr.btn1);click(sr.btn2);click(sr.startBtn);state++;return;}
   var ct=find(stage,"export.cartoon.GameCartoon");if(ct!=null)click(ct);
   var si=find(stage,"export.saveInterface.SaveInter");
   if(state==3 && si!=null){click(si.btn_1);state++;return;}
   if(state>=4 && state<10)state++;
   var sp=find(stage,"export.SelectPLace");
   if(state==10 && sp!=null){click(sp.s1_1);state++;}
   if(tick>84 && state<20){stage.dispatchEvent(new KeyboardEvent("keyDown",true,false,0,68));state=20;}
   else if(state==20){stage.dispatchEvent(new KeyboardEvent("keyUp",true,false,0,68));state++;}
  });
  timer.start();
 }
 #end
}
