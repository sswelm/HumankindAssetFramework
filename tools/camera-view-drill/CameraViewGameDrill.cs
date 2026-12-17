using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Reflection.Emit; using System.Runtime.Serialization;
using HarmonyLib; using HumankindAssetFramework; using UnityEngine;
// Map view persistence (Patches/CameraPersistPatch.cs) on the installed game's own code, in a Unity editor:
// PresentationStartupController, PresentationCameraController, PresentationCameraMover and StorageContainerInfo, with a
// real Camera. First without the hooks, as the control (the game opens on the capital); then save, quit and load with the
// plugin's hooks applied as the plugin applies them. Built and run by tools/camera_view_game_drill.sh.
//
// NOT the game's here: the map (a flat plane), the zoom's height and tilt curves, where the capital is, the player's input
// (none, or a held rotation key), the bodies of Sandbox.Save and Sandbox.Load (the hooks on them run), and the store a
// save's metadata is kept in (a container filled by the drill; the game's StorageContainerInfo reads it).
public class Ground : IPickableZone {
  public const float W=2000f, H=1200f;
  public bool UseMapCycling => true; public float WorldWidth => W;
  public void SetCustomHeightPlaneHeight(float v){}
  static bool At(Ray r, ref RaycastHit h, float y){ if(r.direction.y==0) return false; float t=(y-r.origin.y)/r.direction.y; if(t<0) return false; h.point=r.origin+r.direction*t; return true; }
  public bool Pick(Ray r, ref RaycastHit h)=>At(r,ref h,3f);
  public bool PickInfinitePlane(Ray r, ref RaycastHit h)=>At(r,ref h,0f);
  public bool PickLowerPlaneHeight(Ray r, ref RaycastHit h)=>At(r,ref h,0f);
  public bool PickHigherPlaneHeight(Ray r,float m, ref RaycastHit h)=>At(r,ref h,8f+m);
  public Bounds GetVisibleZoneBounds()=>new Bounds(new Vector3(W/2,0,H/2),new Vector3(W,0,H));
}
public static class CameraViewGameDrill {
  const BindingFlags ALL=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
  static StreamWriter o; static int checks, fails; static Assembly game, first; static Type P(string n)=>game.GetType("Amplitude.Mercury.Presentation."+n,true);
  static void Check(string w,bool ok,string d=""){ checks++; if(!ok) fails++; o.WriteLine((ok?"PASS  ":"FAIL  ")+w+(d!=""?"   ["+d+"]":"")); o.Flush(); }
  static readonly Vector3 Capital=new Vector3(300,3,300);
  static Camera cam; static object mover, ctl, startup, seq; static object sandbox; static Type tSandbox,tInfo; static Action<object,float> update; static Vector4 keys;
  static bool Skip()=>false;
  static bool Cap(object __instance, Vector2 screenPositionIn01,float zoomLevel,float focusTimeMultplier){ AccessTools.Method(__instance.GetType(),"FocusCameraAt",new[]{typeof(Vector3),typeof(Vector2),typeof(float),typeof(float)}).Invoke(__instance,new object[]{Capital,screenPositionIn01,zoomLevel,focusTimeMultplier}); return false; }
  static bool Keys(ref Vector4 __result){ __result=keys; return false; }
  static bool Zero(ref float __result){ __result=0; return false; }
  static bool No(ref bool __result){ __result=false; return false; }
  static void NoAudio(object a,object b){}
  static IEnumerable<CodeInstruction> DropAudio(IEnumerable<CodeInstruction> ins){ int n=0; foreach(var i in ins){ if(i.operand is MethodInfo m && m.Name=="SendAudioEvent"){ n++; int c=m.GetParameters().Length+1; for(int k=0;k<c;k++){ var p=new CodeInstruction(OpCodes.Pop); if(k==0) p.labels.AddRange(i.labels); yield return p; } continue;} yield return i; } if(n!=1) throw new Exception("audio calls "+n); }
  static void FillEvents(object snap){ int n=0; for(var t=snap.GetType();t!=null;t=t.BaseType) foreach(var f in t.GetFields(ALL|BindingFlags.DeclaredOnly)) if(f.FieldType.Name=="PresentationDataChangedCollection"){ f.SetValue(snap,Activator.CreateInstance(f.FieldType,true)); n++; } if(n!=1) throw new Exception("collections "+n); }
  static object Make(Type t){ var x=FormatterServices.GetUninitializedObject(t); typeof(UnityEngine.Object).GetField("m_CachedPtr",ALL).SetValue(x,new IntPtr(1)); return x; }
  static void Set(object x,string f,object v){ var fi=AccessTools.Field(x.GetType(),f); if(fi==null) throw new Exception("no field "+f); fi.SetValue(x,v); }
  static object Get(object x,string f)=>AccessTools.Field(x.GetType(),f).GetValue(x);
  static void Stat(string f,object v)=>AccessTools.Field(P("Presentation"),f).SetValue(null,v);
  static void Frames(int n){ for(int i=0;i<n;i++) update(mover,1f/60f); }
  static void Ticks(){ for(int i=0;i<15;i++) CameraPersist.Tick(); }
  static float Zoom=>(float)AccessTools.Property(mover.GetType(),"ZoomRatio").GetValue(mover);
  static void Begin(){   // a fresh presentation, as a session start makes one; the camera starts where a scene puts it
    cam.transform.position=new Vector3(0,50,0); cam.transform.eulerAngles=new Vector3(45,0,0);
    mover=Activator.CreateInstance(P("PresentationCameraMover")); typeof(UnityEngine.Object).GetField("m_CachedPtr",ALL).SetValue(mover,new IntPtr(1));
    Set(mover,"camera",cam); Set(mover,"cameraTransform",cam.transform); Set(mover,"pickableZone",new Ground()); Set(mover,"enablePanning",false);
    var tp=game.GetType("MercuryCameraMoverProfile",true); var prof=FormatterServices.GetUninitializedObject(tp); var mm=tp.GetNestedType("MinMaxCurve");
    Func<float,float,object> lin=(a,b)=>mm.GetMethod("DefaultLinear").Invoke(null,new object[]{a,b});
    Set(prof,"Altitude",lin(14,300)); Set(prof,"CameraAngle",lin(28,80)); Set(prof,"TranslationSpeed",lin(20,200)); Set(prof,"UpperScreenPartInMap",lin(.5f,.7f)); Set(prof,"LowerScreenPartInMap",lin(.5f,.3f)); Set(prof,"ScrollWheelMaxVelocity",lin(1,1));
    Set(prof,"KeyboardRotationSpeed",50f); Set(prof,"RotationPickYPosition",.5f); Set(prof,"ScrollWheelAbscissaStepCount",10); Set(prof,"MinDistanceFromGround",2f);
    var arr=Array.CreateInstance(tp,1); arr.SetValue(prof,0); Set(mover,"profileInstances",arr);
    ctl=Make(P("PresentationCameraController")); Set(ctl,"mercuryCameraMover",mover); Stat("PresentationCameraController",ctl);
    seq=Make(P("PresentationCameraSequenceController")); Set(seq,"currentPlayingSequence",-1); Stat("PresentationCameraSequenceController",seq);
    Stat("PresentationVisibilityController",Make(P("PresentationVisibilityController")));
    startup=Make(P("PresentationStartupController")); Set(startup,"FocusTimeMultiplier",.2f); Set(startup,"EndingFocusZoomValue",.1f); Set(startup,"StartingFocusZoomValue",.3f); Set(startup,"FocusPosInScreen01",new Vector2(.5f,.5f)); Stat("PresentationStartupController",startup);
    Frames(3);
  }
  static Vector3 behindPos;
  static void Start(){ var m=AccessTools.Method(startup.GetType(),"SetPresentationStartupFlag"); var e=m.GetParameters()[0].ParameterType;
    m.Invoke(startup,new[]{Enum.ToObject(e,1)}); Frames(2); m.Invoke(startup,new[]{Enum.ToObject(e,2)}); Frames(30); behindPos=cam.transform.position;
    AccessTools.Method(startup.GetType(),"OnGameStarted").Invoke(startup,null); Frames(1); firstShown=cam.transform.position; Frames(120); Ticks(); }
  static Vector3 firstShown;
  static void End(){ foreach(var f in new[]{"PresentationCameraController","PresentationCameraSequenceController","PresentationStartupController","PresentationVisibilityController"}) Stat(f,null); Ticks(); }
  static object Info(string n){ object b=FormatterServices.GetUninitializedObject(tInfo); foreach(var f in tInfo.GetFields(ALL)) if(f.Name=="Name"||f.Name.Contains("<Name>")||f.Name=="name") f.SetValue(b,n); if((string)UniversalInject.GetMember(b,"Name")!=n) throw new Exception("StorageContainerInfo.Name"); return b; }
  static MethodInfo Sb(string n){ foreach(var m in tSandbox.GetMethods(ALL)) if(m.Name==n&&m.GetParameters().Length>=1&&m.GetParameters()[0].ParameterType==tInfo) return m; throw new Exception(n); }
  // ---- the saves' own metadata: name -> what TryGetMetadata finds ----
  static readonly Dictionary<string,object> containers=new Dictionary<string,object>(); static int clock;
  static bool Container(string name, ref object storageContainer, ref bool __result){ __result=containers.TryGetValue(name,out storageContainer); return false; }
  static void Written(string n,bool withTime=true){   // the game has written save n (again): a new time in its metadata
    var t=GameBinding.Cached("Amplitude.Framework.Storage.LocalDrive.LocalDriveStorageContainer"); var c=FormatterServices.GetUninitializedObject(t); GC.SuppressFinalize(c);
    var meta=new Dictionary<string,string>(); if(withTime) meta["GameSaveMetadata::DateTime"]=(string)Convert.ChangeType(new DateTime(2026,12,17,8,0,0).AddSeconds(++clock),typeof(string),System.Globalization.CultureInfo.InvariantCulture);
    AccessTools.Field(t,"metadataDictionary").SetValue(c,meta); containers[n]=c; }
  static void Save(string n){ Written(n); var m=Sb("Save"); var a=new object[m.GetParameters().Length]; a[0]=Info(n); a[1]=Enum.ToObject(m.GetParameters()[1].ParameterType,0); m.Invoke(sandbox,a); }
  static void Load(string n){ Sb("Load").Invoke(sandbox,new[]{Info(n)}); }
  static void Game(string id)=>AccessTools.Field(tSandbox,"GameID").SetValue(null,id);
  static void Look(Vector3 p,float z){ AccessTools.Method(ctl.GetType(),"FocusCameraAt",new[]{typeof(Vector3),typeof(Vector2),typeof(float),typeof(float)}).Invoke(ctl,new object[]{p,new Vector2(.5f,.5f),z,1f}); Frames(240); }
  static Vector3 Centre(){ var t=cam.transform; return t.position+t.forward*(t.position.y/-t.forward.y); }
  static bool Near(Vector3 a,Vector3 b,float e=.05f)=>(a-b).magnitude<e;
  static bool AtCapital()=>Near(new Vector3(CentreAt(3f).x,3,CentreAt(3f).z),Capital,.5f)&&Mathf.Abs(Zoom-.1f)<.002f;
  static Vector3 CentreAt(float y){ var t=cam.transform; return t.position+t.forward*((t.position.y-y)/-t.forward.y); }
  static string S(Vector3 v)=>v.ToString("F3")+" z"+Zoom.ToString("F4");
  static readonly List<string> log=new List<string>();
  public static int Run(string work){
    o=new StreamWriter(work+"/result.txt"); game=Assembly.Load("Assembly-CSharp"); o.WriteLine("game "+game.Location);
    tSandbox=GameBinding.Sandbox; var lm=0; foreach(var m in tSandbox.GetMethods(ALL)) if(m.Name=="Load"&&m.GetParameters().Length==1&&m.GetParameters()[0].ParameterType.Name=="StorageContainerInfo"){ tInfo=m.GetParameters()[0].ParameterType; lm++; } if(lm!=1) throw new Exception("Load x"+lm);
    string cfg=work+"/config"; if(Directory.Exists(cfg)) Directory.Delete(cfg,true); Directory.CreateDirectory(cfg);
    AccessTools.Property(typeof(BepInEx.Paths),"ConfigPath").SetValue(null,cfg); AccessTools.Property(typeof(BepInEx.Paths),"BepInExConfigPath").SetValue(null,cfg+"/BepInEx.cfg");
    Plugin.Log=new BepInEx.Logging.ManualLogSource("drill"); Plugin.Log.LogEvent+=(s,e)=>log.Add(e.Level+": "+e.Data);
    var cf=new BepInEx.Configuration.ConfigFile(cfg+"/drill.cfg",true); Plugin.PersistCameraView=cf.Bind("Factory","PersistCameraView",true); Plugin.PersistUnitFacing=cf.Bind("Factory","PersistUnitFacing",false); Plugin.VerboseLog=cf.Bind("General","VerboseLog",true);
    var h=new Harmony("drill"); var me=typeof(CameraViewGameDrill); Func<string,HarmonyMethod> H=n=>new HarmonyMethod(me.GetMethod(n,ALL));
    var tm=P("PresentationCameraMover"); var abs=game.GetType("AbstractMercuryCameraMover",true);
    h.Patch(AccessTools.Method(tm,"GetBaseKeyboardAndControllerMove"),H("Keys")); h.Patch(AccessTools.Method(tm,"GetZoomInOnCursor"),H("Zero")); h.Patch(AccessTools.Method(tm,"GetActionMouseGrabbing"),H("No"));
    var ts=P("PresentationStartupController"); h.Patch(AccessTools.Method(ts,"SendPresentationStartedInstruction"),H("Skip")); 
    h.Patch(AccessTools.Method(ts,"GetPositionToFocus"),H("Skip")); h.Patch(AccessTools.Method(ts,"OnGameStarted"),null,null,H("DropAudio"));
    h.Patch(AccessTools.Method(P("PresentationVisibilityController"),"RefreshVisibility",new Type[0]),H("Skip"));
    h.Patch(AccessTools.Method(game.GetType("Amplitude.Mercury.LoadingScreen")??GameBinding.LoadingScreen,"Lock"),H("Skip"));
    foreach(var m in P("PresentationCameraController").GetMethods(ALL)) if(m.Name=="FocusCameraAt"&&m.GetParameters().Length==4&&m.GetParameters()[0].ParameterType.Name=="WorldPosition") h.Patch(m,H("Cap"));
    var snaps=GameBinding.InteropSnapshots; var ss=AccessTools.Field(snaps,"SandboxSnapshot"); object snap=FormatterServices.GetUninitializedObject(ss!=null?ss.FieldType:AccessTools.Property(snaps,"SandboxSnapshot").PropertyType); FillEvents(snap); if(ss!=null) ss.SetValue(null,snap); else { var sp=AccessTools.Property(snaps,"SandboxSnapshot"); sp.SetValue(null,snap); }
    var evt=AccessTools.Inner(GameBinding.Cached("Amplitude.Mercury.Interop.Snapshot"),"PresentationDataChangedCollection"); h.Patch(AccessTools.Method(evt,"op_Addition"),H("Skip"));
    var dm=new DynamicMethod("upd",null,new[]{typeof(object),typeof(float)},abs,true); var il=dm.GetILGenerator(); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Castclass,abs); il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call,AccessTools.Method(abs,"UpdateCamera")); il.Emit(OpCodes.Ret); update=(Action<object,float>)dm.CreateDelegate(typeof(Action<object,float>));
    h.Patch(Sb("Save"),H("Skip")); h.Patch(Sb("Load"),H("Skip")); sandbox=FormatterServices.GetUninitializedObject(tSandbox);
    h.Patch(AccessTools.Method(GameBinding.Cached("Amplitude.Framework.Storage.StorageContainer"),"TryGetStorageContainer",new[]{typeof(string),typeof(string),GameBinding.Cached("Amplitude.Framework.Storage.StorageContainer").MakeByRefType()}),H("Container"));
    cam=new GameObject("cam").AddComponent<Camera>(); cam.fieldOfView=35; Game("A");

    Begin(); Start(); Check("CONTROL, no hooks: the game opens on the capital at zoom 0.1",AtCapital(),S(Centre())); End();
    foreach(var t in new[]{typeof(Hk_SandboxSave),typeof(Hk_SandboxLoad),typeof(Hk_CameraStartupFocus),typeof(Hk_CameraGameStarted)}){ var r=h.CreateClassProcessor(t).Patch(); Check(t.Name+" applies to the game's method",r!=null&&r.Count==1); }

    Begin(); Start(); Check("a new game (no load) still opens on the capital",AtCapital(),S(Centre()));
    var cases=new (string n,Vector3 p,float z)[]{ ("mid map",new Vector3(700,0,500),.45f),("closest",new Vector3(1500,0,900),0f),("farthest",new Vector3(1000,0,600),1f),("map edge",new Vector3(900,0,1190),.2f),("scrolled 2 worlds east",new Vector3(4700,0,400),.3f),("scrolled west",new Vector3(-900,0,400),.15f) };
    foreach(var c in cases){ Look(c.p,c.z); Ticks(); var pos=cam.transform.position; var e=cam.transform.eulerAngles; float z=Zoom; Save(c.n); End(); Load(c.n); Begin(); Start();
      Check(c.n+": same camera after the load",Near(pos,cam.transform.position)&&Mathf.Abs(z-Zoom)<1e-4f&&Mathf.Abs(e.x-cam.transform.eulerAngles.x)<.01f,"saved "+pos.ToString("F3")+" z"+z.ToString("F4")+" -> "+cam.transform.position.ToString("F3")+" z"+Zoom.ToString("F4"));
      Check(c.n+": already there behind the loading screen, and on the first frame shown",Near(pos,behindPos,.5f)&&Near(pos,firstShown,.5f),behindPos.ToString("F3")+" / "+firstShown.ToString("F3")); }
    Look(new Vector3(800,0,500),.3f); keys=new Vector4(0,0,0,1); Frames(25); Ticks(); var ce=Centre(); float yaw=cam.transform.eulerAngles.y; Save("turned"); keys=Vector4.zero; End(); Load("turned"); Begin(); Start();
    Check("saved while turned: the same point at the centre, the map straight again",Near(ce,Centre())&&yaw>3&&Mathf.Abs(cam.transform.eulerAngles.y)<.01f,"yaw "+yaw+" centre "+ce+" -> "+Centre());
    Look(new Vector3(600,0,400),.25f); Ticks(); var keep=cam.transform.position; Set(seq,"currentPlayingSequence",0); Look(new Vector3(1700,0,200),.05f); Ticks(); Save("cinematic"); End(); Load("cinematic"); Begin(); Start();
    Check("saved during a cinematic: the player's own last view",Near(keep,cam.transform.position),S(cam.transform.position));
    Save("at once"); End(); Load("at once"); Begin(); Start(); Check("loaded and saved again without moving",Near(keep,cam.transform.position),S(cam.transform.position));
    Look(new Vector3(650,0,450),.35f); Ticks(); Save("quick-save"); End(); Written("quick-save"); Load("quick-save"); Begin(); Start(); Check("the save overwritten without HAF: the old view is not used",AtCapital(),S(Centre()));
    Look(new Vector3(650,0,450),.35f); Ticks(); Save("quick-save"); Plugin.PersistCameraView.Value=false; Look(new Vector3(1200,0,700),.35f); Save("quick-save"); Plugin.PersistCameraView.Value=true; End(); Load("quick-save"); Begin(); Start(); Check("the save overwritten with the switch off: the old view is not used",AtCapital(),S(Centre()));
    Look(new Vector3(650,0,450),.35f); Ticks(); Save("quick-save"); Look(new Vector3(1200,0,700),.35f); Ticks(); Save("quick-save"); End(); Load("quick-save"); Begin(); Start(); Check("the save overwritten with HAF: the newer view",Near(new Vector3(1200,0,700),Centre(),.1f),S(Centre()));
    Written("old format",false); End(); Load("old format"); Begin(); Start(); Check("a save without a time: the capital",AtCapital(),S(Centre()));
    End(); Written("no such save"); Load("no such save"); Begin(); Start(); Check("a save without a file: the capital",AtCapital(),S(Centre()));
    End(); Load("mid map"); Game("NEW"); Begin(); Start(); Check("a load that was given up, then a new game: the capital",AtCapital(),S(Centre())); Game("A");
    End(); Load("mid map"); Begin(); Start(); Check("and the save still opens on its view afterwards",!AtCapital()&&Near(new Vector3(700,0,500),Centre(),.1f),S(Centre()));
    End(); log.Clear(); File.WriteAllText(CameraPersist.FileFor("mid map"),"rubbish"); Load("mid map"); Begin(); Start(); Check("an unreadable file: the capital, and one warning",AtCapital()&&log.FindAll(l=>l.StartsWith("Warning")).Count==1,string.Join(" | ",log.ToArray()));
    End(); Plugin.PersistCameraView.Value=false; Load("closest"); Begin(); Start(); Check("switched off: the capital",AtCapital(),S(Centre())); var before=Directory.GetFiles(cfg+"/haf_state/camera").Length; Look(new Vector3(700,0,500),.4f); Ticks(); Save("off"); Check("switched off: no file written",Directory.GetFiles(cfg+"/haf_state/camera").Length==before); Plugin.PersistCameraView.Value=true;
    Check("no error logged",log.FindAll(l=>l.StartsWith("Error")).Count==0,string.Join(" | ",log.FindAll(l=>l.StartsWith("Error")).ToArray()));
    o.WriteLine("a view file: "+File.ReadAllText(CameraPersist.FileFor("farthest")).Trim()); o.WriteLine("TOTAL checks "+checks+" failed "+fails); o.Close(); return fails==0?0:1;
  }
}
