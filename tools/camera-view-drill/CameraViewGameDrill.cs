using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Reflection.Emit; using System.Runtime.Serialization;
using HarmonyLib; using HumankindAssetFramework; using UnityEngine;
using UnityEngine.Rendering;
// Map view persistence (Patches/CameraPersistPatch.cs) on the installed game's own code, in a Unity editor:
// PresentationStartupController, PresentationCameraController, PresentationCameraMover and SaveHelper, with a
// real Camera. First without the hooks, as the control (the game opens on the capital); then save, quit and load with the
// plugin's hooks applied as the plugin applies them. Built and run by tools/camera_view_game_drill.sh.
// Then free map rotation: the plugin's poll, cinematic start hook and the game's mover, frame by frame.
// The yield icon check uses the game's matrix binders, camera service and output types with a small registered pass.
//
// NOT the game's here: the map (a flat plane), the zoom's height and tilt curves, the rotation speed (50 degrees a second,
// the profile class's default), the camera's pose when a session starts, where the capital is, the player's input
// (none, or a held rotation key), the sequence controller's timing, and the bodies of StartSequence, Sandbox.Save
// and Sandbox.Load. The save stand-in writes a real
// descriptor with SaveHelper into an isolated container, and the load stand-in reads it with the same helper.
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
  static StreamWriter o; static int checks, fails; static Assembly game; static Type P(string n)=>game.GetType("Amplitude.Mercury.Presentation."+n,true);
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
  // Free map rotation (Patches/CameraFreeRotate.cs): frames as the game runs them, the plugin's poll and then the mover.
  static float Yaw=>((Vector3)AccessTools.Property(mover.GetType(),"TheoricalCameraEulerAngles").GetValue(mover)).y;   // the mover's own heading, -180..180
  static bool Stock=>(bool)Get(mover,"AutoResetRotation");
  static MethodInfo startSequence;
  static void StartCinematic(){
    Set(seq,"currentPlayingSequence",0);
    startSequence.Invoke(FormatterServices.GetUninitializedObject(startSequence.DeclaringType),null);
  }
  static float turned, drift, maxYaw, maxStep; static bool keepCamera;
  static void Turn(float key,int frames){ turned=0; drift=0; maxYaw=0; maxStep=0; var pivot=CentreAt(3f); keys=new Vector4(0,0,0,key);
    for(int i=0;i<frames;i++){ float a=Yaw; CameraFreeRotate.Tick(); update(mover,1f/60f); float d=Mathf.DeltaAngle(a,Yaw); turned+=d; maxStep=Mathf.Max(maxStep,Mathf.Abs(d)); maxYaw=Mathf.Max(maxYaw,Mathf.Abs(Yaw)); drift=Mathf.Max(drift,(CentreAt(3f)-pivot).magnitude); }
    keys=Vector4.zero; }
  static void TurnTo(float heading){ keys=new Vector4(0,0,0,1); for(int i=0;i<2000&&Mathf.Abs(Mathf.DeltaAngle(Yaw,heading))>1.5f;i++){ CameraFreeRotate.Tick(); update(mover,1f/60f); } keys=Vector4.zero; Turn(0,120); }
  static float Zoom=>(float)AccessTools.Property(mover.GetType(),"ZoomRatio").GetValue(mover);
  static void Begin(){   // a fresh presentation, as a session start makes one; the camera starts where a scene puts it
    if(!keepCamera){ cam.transform.position=new Vector3(0,50,0); cam.transform.eulerAngles=new Vector3(45,0,0); }   // keepCamera: the camera as the last session left it, heading and all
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
  static Vector3 behindPos, behindCentre;
  static void Start(bool sample = true){ var m=AccessTools.Method(startup.GetType(),"SetPresentationStartupFlag"); var e=m.GetParameters()[0].ParameterType;
    m.Invoke(startup,new[]{Enum.ToObject(e,1)}); Frames(2); m.Invoke(startup,new[]{Enum.ToObject(e,2)}); Frames(30); behindPos=cam.transform.position; behindCentre=CentreAt(3f);
    AccessTools.Method(startup.GetType(),"OnGameStarted").Invoke(startup,null); Frames(1); firstShown=cam.transform.position; Frames(120); if(sample) Ticks(); }
  static Vector3 firstShown;
  static void End(){ foreach(var f in new[]{"PresentationCameraController","PresentationCameraSequenceController","PresentationStartupController","PresentationVisibilityController"}) Stat(f,null); Ticks(); }
  static object Info(string n)=>Activator.CreateInstance(tInfo,n,"camera-drill");
  static MethodInfo Sb(string n){ foreach(var m in tSandbox.GetMethods(ALL)) if(m.Name==n&&m.GetParameters().Length>=1&&m.GetParameters()[0].ParameterType==tInfo) return m; throw new Exception(n); }
  static string descriptorDir;
  static bool failSave;
  static Guid campaign = Guid.NewGuid();
  static DateTime clock = new DateTime(2026,12,17,8,0,0,DateTimeKind.Utc);
  static string DescriptorPath(string name, string extension) => Path.Combine(descriptorDir,name + extension);

  static void Written(string name, DateTime? timestamp = null, string extension = ".bin")
  {
    var descriptor = Activator.CreateInstance(GameBinding.GameSaveDescriptor);
    Set(descriptor,"GUID",campaign);
    Set(descriptor,"DateTime",timestamp ?? clock.AddSeconds(1));
    Set(descriptor,"Title",name);
    var session = AccessTools.Field(descriptor.GetType(),"GameSaveSessionDescriptor");
    session.SetValue(descriptor,Activator.CreateInstance(session.FieldType));
    var container = FormatterServices.GetUninitializedObject(GameBinding.Cached("Amplitude.Framework.Storage.LocalDrive.LocalDriveStorageContainer"));
    GC.SuppressFinalize(container);
    Set(container,"mountPath",descriptorDir);
    var state = AccessTools.Field(container.GetType(),"<CurrentState>k__BackingField");
    state.SetValue(container,Enum.Parse(state.FieldType,"OpenWrite"));
    var write = AccessTools.Method(GameBinding.SaveHelper,"SaveGameSaveDescriptor");
    var metadata = Activator.CreateInstance(write.GetParameters()[1].ParameterType);
    Set(metadata,"DescriptorFileName",Path.GetFileName(DescriptorPath(name,extension)));
    write.Invoke(null,new[]{container,metadata,descriptor});
    if (!timestamp.HasValue) clock = clock.AddSeconds(1);
  }

  static Action afterDescriptorWritten;

  static bool SaveBody(object __0)
  {
    Written((string)Get(__0,"Name"));
    afterDescriptorWritten?.Invoke();
    if (failSave) throw new InvalidOperationException("simulated failed save after writing the descriptor");
    return false;
  }

  static void Save(string name, Action afterWrite = null)
  {
    var method = Sb("Save");
    var format = Enum.Parse(method.GetParameters()[1].ParameterType,"Binary");
    afterDescriptorWritten = afterWrite;
    try { method.Invoke(sandbox,new[]{Info(name),format,null}); }
    finally { afterDescriptorWritten = null; }
  }

  static object ReadDescriptor(string name, string extension = ".bin")
  {
    var path = DescriptorPath(name,extension);
    var descriptor = AccessTools.Method(GameBinding.SaveHelper,"LoadGameSaveDescriptor",new[]{typeof(string)}).Invoke(null,new object[]{path});
    Set(descriptor,"StorageContainerInfo",Info(name));
    return descriptor;
  }

  static void Load(string name)
  {
    NewSandbox();
    AccessTools.Property(tSandbox,"LastAutoSave").SetValue(sandbox,ReadDescriptor(name));
    Sb("Load").Invoke(sandbox,new[]{Info(name)});
  }

  static void NewSandbox()
  {
    sandbox = FormatterServices.GetUninitializedObject(tSandbox);
    AccessTools.Field(GameBinding.SandboxManager,"Sandbox").SetValue(null,sandbox);
    AccessTools.Field(tSandbox,"GameID").SetValue(null,campaign.ToString());
  }
  static void Look(Vector3 p,float z){ AccessTools.Method(ctl.GetType(),"FocusCameraAt",new[]{typeof(Vector3),typeof(Vector2),typeof(float),typeof(float)}).Invoke(ctl,new object[]{p,new Vector2(.5f,.5f),z,1f}); Frames(240); }
  static Vector3 Centre(){ var t=cam.transform; return t.position+t.forward*(t.position.y/-t.forward.y); }
  static bool Near(Vector3 a,Vector3 b,float e=.05f)=>(a-b).magnitude<e;
  static bool AtCapital()=>Near(new Vector3(CentreAt(3f).x,3,CentreAt(3f).z),Capital,.5f)&&Mathf.Abs(Zoom-.1f)<.002f;
  static Vector3 CentreAt(float y){ var t=cam.transform; return t.position+t.forward*((t.position.y-y)/-t.forward.y); }
  static string S(Vector3 v)=>v.ToString("F3")+" z"+Zoom.ToString("F4");
  static readonly List<string> log=new List<string>();

  // Use the game's two matrix binders, camera service and output types with a small registered pass.
  // The shader drill separately executes a draw recorded before the hook's material write.
  static void CheckIconRenderHooks(BepInEx.Configuration.ConfigFile config)
  {
    CameraIconTurn.BindSettings(config);
    var harmony = new Harmony(Plugin.GUID);
    foreach (var hook in new[] { typeof(Hk_CameraMatrixBound), typeof(Hk_CameraMatrixBoundPlain), typeof(Hk_IconPassFetched) })
      harmony.CreateClassProcessor(hook).Patch();
    var plain = Hk_CameraMatrixBoundPlain.TargetMethod();
    var jittered = Hk_CameraMatrixBound.TargetMethod();
    var fetch = Hk_IconPassFetched.TargetMethod();
    var passType = fetch.GetParameters()[0].ParameterType;
    var service = Make(GameBinding.CameraGraphicService);
    Set(service, "camera", cam);
    AccessTools.Method(service.GetType(), "LoadCommandBuffer").Invoke(service, null);
    var register = AccessTools.Method(service.GetType(), "RegisterCommandBuffer", new[] { passType, typeof(float), typeof(CommandBuffer), typeof(object) });
    var passByName = AccessTools.Method(passType, "GetRenderPassFromName", new[] { typeof(string) });
    var iconPass = passByName.Invoke(null, new object[] { "Feedbacks" });
    var otherPass = passByName.Invoke(null, new object[] { "FxForward" });
    AccessTools.Method(AccessTools.Inner(plain.DeclaringType, "ShaderStrings"), "Load").Invoke(null, null);

    if (!YieldIconShader.Ready(out string reason)) throw new InvalidOperationException(reason);
    var initial = new Material(YieldIconShader.Shader);
    var highRes = new Material(YieldIconShader.Shader);
    var separate = new Material(YieldIconShader.Shader);
    var layer = ScriptableObject.CreateInstance(GameBinding.FxOutputLayer);
    var auxiliaryObject = new GameObject("Icon hook drill auxiliary camera");
    var auxiliary = auxiliaryObject.AddComponent<Camera>();
    var fetched = new List<CommandBuffer>();
    int clipId = Shader.PropertyToID("_CameraWorldToClipMatrix");

    var renderer = Make(GameBinding.FxComponentRenderer);
    var manager = Make(GameBinding.AnimationManager);
    var instance = AccessTools.Field(manager.GetType(), "instance");
    var previous = instance.GetValue(null);
    try
    {
      using (var draw = new CommandBuffer())
      using (var otherDraw = new CommandBuffer())
      using (var matrices = new CommandBuffer())
      {
        var iconOutput = Activator.CreateInstance(GameBinding.FxRenderOutput);
        Set(iconOutput, "currentRenderMaterial", initial);
        Set(iconOutput, "runTimeRenderMaterial", initial);
        var otherOutput = Activator.CreateInstance(GameBinding.FxRenderOutput);
        Set(otherOutput, "currentRenderMaterial", separate);
        Set(otherOutput, "commandBuffer", otherDraw);
        var outputs = Array.CreateInstance(GameBinding.FxRenderOutput, 2);
        outputs.SetValue(iconOutput, 0);
        outputs.SetValue(otherOutput, 1);
        layer.name = YieldIconRules.LayerName;
        Set(layer, "renderOutputs", outputs);
        var layers = Array.CreateInstance(GameBinding.FxOutputLayer, 1);
        layers.SetValue(layer, 0);
        Set(renderer, "fxOutputLayers", layers);
        Set(manager, "fxComponentRenderer", renderer);
        instance.SetValue(null, manager);
        register.Invoke(service, new[] { otherPass, 0f, otherDraw, otherOutput });

        void Fetch(object pass)
        {
          fetched.Clear();
          fetch.Invoke(service, new[] { pass, fetched });
        }

        Matrix4x4 Bind(Camera camera)
        {
          matrices.Clear();
          plain.Invoke(null, new object[] { camera, matrices, false, true });
          return GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix;
        }

        void Face(float yaw) => cam.transform.eulerAngles = new Vector3(45f, yaw, 0f);
        Matrix4x4 Turned(Matrix4x4 clip, float yaw) => clip * Matrix4x4.Rotate(Quaternion.Euler(0f, yaw, 0f));
        bool HasFrame(Material material, Matrix4x4 expected) => material.GetMatrix(clipId) == expected;
        foreach (var material in new[] { initial, highRes, separate }) material.SetMatrix(clipId, Matrix4x4.zero);

        CameraFreeRotate.SetEnabled(true);
        Turn(0, 15);    // let the plugin take this session's mover
        Face(0f);
        CameraIconTurn.Tick();
        Bind(cam);
        Fetch(otherPass);
        Check("north before the first turn leaves the icon material untouched", HasFrame(separate, Matrix4x4.zero));

        // The mover turns and pre-cull adds the draw and selects its high-res material after Plugin.Update.
        Face(90f);
        Set(iconOutput, "commandBuffer", draw);
        Set(iconOutput, "currentRenderMaterial", highRes);
        register.Invoke(service, new[] { iconPass, 0f, draw, iconOutput });
        var clip = Bind(cam);
        Fetch(iconPass);
        Check("first turned render uses the buffer and material created after Update", HasFrame(highRes, Turned(clip, 90f)));
        Check("an inactive material and another pass's material are untouched", HasFrame(initial, Matrix4x4.zero) && HasFrame(separate, Matrix4x4.zero));

        var bindArguments = new object[] { cam, new Vector2(640f, 480f), new Vector2(0.25f, -0.25f), new Rect(0f, 0f, 1f, 1f), matrices, false, true, null, null };
        jittered.Invoke(null, bindArguments);
        Fetch(otherPass);
        Check("the jittered bind supplies the next matching pass", HasFrame(separate, Turned((Matrix4x4)bindArguments[7], 90f)) && HasFrame(highRes, Turned(clip, 90f)));

        Bind(auxiliary);
        Fetch(iconPass);
        Check("another camera's bind is ignored by the map camera's pass", HasFrame(highRes, Turned(clip, 90f)));
        cam.ResetProjectionMatrix();

        CameraFreeRotate.SetEnabled(false);
        CameraIconTurn.Tick();
        Face(20f);
        clip = Bind(cam);
        Fetch(iconPass);
        Check("icons follow the camera during its final spring-back", HasFrame(highRes, Turned(clip, 20f)));
        Face(0f);
        clip = Bind(cam);
        Fetch(iconPass);
        Check("at north the hook writes the plain camera matrix", HasFrame(highRes, clip));
        Face(-25f);
        CameraIconTurn.Tick();
        clip = Bind(cam);
        Fetch(iconPass);
        Check("a later stock rotation keeps the icons facing north", HasFrame(highRes, clip));
      }
    }
    finally
    {
      instance.SetValue(null, previous);
      UnityEngine.Object.DestroyImmediate(auxiliaryObject);
      UnityEngine.Object.DestroyImmediate(layer);
      UnityEngine.Object.DestroyImmediate(initial);
      UnityEngine.Object.DestroyImmediate(highRes);
      UnityEngine.Object.DestroyImmediate(separate);
      harmony.UnpatchSelf();
    }
  }

  public static int Run(string work){
    o=new StreamWriter(work+"/result.txt"); game=Assembly.Load("Assembly-CSharp"); o.WriteLine("game "+game.Location);
    tSandbox=GameBinding.Sandbox; var lm=0; foreach(var m in tSandbox.GetMethods(ALL)) if(m.Name=="Load"&&m.GetParameters().Length==1&&m.GetParameters()[0].ParameterType.Name=="StorageContainerInfo"){ tInfo=m.GetParameters()[0].ParameterType; lm++; } if(lm!=1) throw new Exception("Load x"+lm);
    string cfg=work+"/config"; Directory.CreateDirectory(cfg);
    descriptorDir=work+"/descriptors"; Directory.CreateDirectory(descriptorDir);
    AccessTools.Property(typeof(BepInEx.Paths),"ConfigPath").SetValue(null,cfg); AccessTools.Property(typeof(BepInEx.Paths),"BepInExConfigPath").SetValue(null,cfg+"/BepInEx.cfg");
    Plugin.Log=new BepInEx.Logging.ManualLogSource("drill"); Plugin.Log.LogEvent+=(s,e)=>log.Add(e.Level+": "+e.Data);
    var cf=new BepInEx.Configuration.ConfigFile(cfg+"/drill.cfg",true); Plugin.PersistCameraView=CameraPersist.BindSetting(cf); CameraFreeRotate.BindSettings(cf); Plugin.PersistUnitFacing=cf.Bind("Factory","PersistUnitFacing",false); Plugin.VerboseLog=cf.Bind("General","VerboseLog",true);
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
    var saveBody = H("SaveBody"); saveBody.priority = Priority.Last;
    h.Patch(Sb("Save"),saveBody); h.Patch(Sb("Load"),H("Skip")); NewSandbox();
    cam=new GameObject("cam").AddComponent<Camera>(); cam.fieldOfView=35;

    Begin(); Start(); Check("CONTROL, no hooks: the game opens on the capital at zoom 0.1",AtCapital(),S(Centre())); End();
    foreach(var t in new[]{typeof(Hk_SandboxSave),typeof(Hk_SandboxLoad),typeof(Hk_CameraStartupFocus),typeof(Hk_CameraGameStarted),typeof(Hk_CameraSaveDescriptor),typeof(Hk_CameraSequenceStart)}){ var r=h.CreateClassProcessor(t).Patch(); Check(t.Name+" applies to the game's method",r!=null&&r.Count==1); }
    startSequence=AccessTools.Method(P("CameraSequenceExecuter"),"StartSequence");
    var skipSequenceBody=H("Skip"); skipSequenceBody.priority=Priority.Last;
    h.Patch(startSequence,skipSequenceBody);

    Begin(); Start(); Check("a new game (no load) still opens on the capital",AtCapital(),S(Centre()));
    var cases=new (string n,Vector3 p,float z)[]{ ("mid map",new Vector3(700,0,500),.45f),("closest",new Vector3(1500,0,900),0f),("farthest",new Vector3(1000,0,600),1f),("map edge",new Vector3(900,0,1190),.2f),("scrolled 2 worlds east",new Vector3(4700,0,400),.3f),("scrolled west",new Vector3(-900,0,400),.15f) };
    foreach(var c in cases){ Look(c.p,c.z); Ticks(); var pos=cam.transform.position; var e=cam.transform.eulerAngles; float z=Zoom; Save(c.n); End(); Load(c.n); Begin(); Start();
      Check(c.n+": same camera after the load",Near(pos,cam.transform.position)&&Mathf.Abs(z-Zoom)<1e-4f&&Mathf.Abs(e.x-cam.transform.eulerAngles.x)<.01f,"saved "+pos.ToString("F3")+" z"+z.ToString("F4")+" -> "+cam.transform.position.ToString("F3")+" z"+Zoom.ToString("F4"));
      Check(c.n+": already there behind the loading screen, and on the first frame shown",Near(pos,behindPos,.5f)&&Near(pos,firstShown,.5f),behindPos.ToString("F3")+" / "+firstShown.ToString("F3")); }
    Check("free rotation is on by default, and takes no key of its own",Plugin.FreeCameraRotation.Value&&Plugin.CameraFaceNorthKey.Value==KeyCode.None);
    CameraFreeRotate.SetEnabled(false); Check("switched off in the config: the config file says so",File.ReadAllText(cf.ConfigFilePath).Contains("FreeCameraRotation = false"));
    Turn(0,1); Look(new Vector3(800,0,500),.3f); keys=new Vector4(0,0,0,1); Frames(25); Ticks(); var ce=Centre(); float yaw=cam.transform.eulerAngles.y; Save("turned"); keys=Vector4.zero; CameraFreeRotate.SetEnabled(true); End(); Load("turned"); Begin(); Start();
    Check("free rotation off, saved in the game's own swing, loaded with it on: the same point at the centre, the map straight",Near(ce,Centre())&&yaw>3&&Mathf.Abs(cam.transform.eulerAngles.y)<.01f,"yaw "+yaw+" centre "+ce+" -> "+Centre());
    // ---- free map rotation, on the mover of the session that just started ----
    CameraFreeRotate.SetEnabled(false); Turn(0,1);
    Look(new Vector3(1000,0,600),.3f); Turn(1,180); float stockMax=maxYaw; Turn(0,120);
    Check("CONTROL, free rotation off: the game turns under 36 degrees and springs back",stockMax>20&&stockMax<36&&Mathf.Abs(Yaw)<.1f,"largest "+stockMax+", then "+Yaw);
    CameraFreeRotate.SetEnabled(true); Turn(0,20);
    Check("switched on: the mover's own switch is held off",!Stock);
    Turn(1,540);
    Check("the rotate key held 9 s: all the way round and on",Mathf.Abs(turned)>400&&drift<.5f,"turned "+turned+", the screen centre moved "+drift);
    Turn(0,60); float rest=Yaw; Turn(0,180);
    Check("the key let go: the camera stays turned",Mathf.Abs(rest)>36&&Mathf.Abs(Mathf.DeltaAngle(rest,Yaw))<.01f,"at "+rest+", three seconds later "+Yaw);
    float cy=Yaw; var cineCentre=CentreAt(3f); StartCinematic();
    Check("a cinematic about to start: the map faces north at once, and the mover is the game's own",Mathf.Abs(cy)>36&&Mathf.Abs(Yaw)<.01f&&Mathf.Abs(Mathf.DeltaAngle(cam.transform.eulerAngles.y,0f))<.01f&&Stock,"from "+cy+" to "+Yaw);
    Check("facing north for the cinematic keeps the point on the map in view",Near(cineCentre,CentreAt(3f)),cineCentre+" -> "+CentreAt(3f));
    Turn(1,180); float cineMax=maxYaw;
    Check("during the cinematic the game's own limit holds, and HAF leaves the mover alone",cineMax>20&&cineMax<36&&Stock,"largest "+cineMax);
    StartCinematic();
    Check("a chained cinematic starts north again after stock camera rotation",Mathf.Abs(Yaw)<.01f&&Stock,"yaw "+Yaw);
    Set(seq,"currentPlayingSequence",-1); Turn(0,240);
    Check("the cinematic over: back to the heading the player had, and free again",Mathf.Abs(Mathf.DeltaAngle(cy,Yaw))<.5f&&!Stock,"was "+cy+", now "+Yaw);
    // the camera's transform reports this heading as about 190: north is the SHORT way round from there
    TurnTo(-170); float fromYaw=Yaw; CameraFreeRotate.AskNorth(); Turn(0,240);
    Check("face north from about -170: the short way, around the screen centre, and still free",fromYaw<-150&&Mathf.Abs(Yaw)<.1f&&Mathf.Abs(turned+fromYaw)<1f&&drift<.5f&&!Stock,"from "+fromYaw+" turned "+turned+", the screen centre moved "+drift);
    TurnTo(150); float turnedAt=Yaw; CameraFreeRotate.SetEnabled(false); Turn(0,300);
    Check("switched off while turned: the map turns back smoothly, then the game's switch is back",turnedAt>140&&Mathf.Abs(Yaw)<.1f&&drift<.5f&&maxStep<12f&&Stock,"from "+turnedAt+", largest step in one frame "+maxStep+", the screen centre moved "+drift);
    Turn(1,180); stockMax=maxYaw; Turn(0,120);
    Check("and the game's own limit is back",stockMax>20&&stockMax<36&&Mathf.Abs(Yaw)<.1f,"largest "+stockMax+", then "+Yaw);
    StartCinematic();
    CameraFreeRotate.SetEnabled(true); Turn(1,180);
    Check("enabling free rotation during a stock cinematic leaves its camera under game control",Stock&&maxYaw<36f,"largest "+maxYaw);
    Set(seq,"currentPlayingSequence",-1); Turn(0,120);
    Check("after the stock cinematic ends, the enabled setting takes effect",!Stock);
    Stat("PresentationCameraController",null); Turn(0,20);
    Check("a live mover detached from the presentation gets its stock setting back",Stock);
    Set(mover,"AutoResetRotation",true); Stat("PresentationCameraController",ctl); Turn(0,20);
    // The plugin looks the mover up every 15th frame: five tries at different moments of that count, so that stopping
    // at once cannot pass by the luck of one.
    bool midOk=true; string midWhy="";
    for(int rep=0;rep<5;rep++){ CameraFreeRotate.SetEnabled(true); TurnTo(150); Turn(0,rep*3); CameraFreeRotate.SetEnabled(false); Turn(0,10); float midTurn=Yaw; CameraFreeRotate.SetEnabled(true); Turn(0,180); float stay=Yaw; Turn(0,60);
      midOk&=midTurn<140&&midTurn>60&&Mathf.Abs(Mathf.DeltaAngle(midTurn,stay))<15f&&Mathf.Abs(Mathf.DeltaAngle(stay,Yaw))<.01f&&!Stock; midWhy+=(rep>0?", ":"")+midTurn.ToString("F1")+" -> "+Yaw.ToString("F1"); }
    Check("switched off and on again in mid-turn, at five moments: the camera stops near where it had got to, and is free",midOk,"switched on again at -> rests at: "+midWhy);
    TurnTo(-150); float negAt=Yaw; CameraFreeRotate.SetEnabled(false); Turn(0,300);
    Check("switched off while turned the other way (the camera reports about 210): back the short way, no jump",negAt<-140&&Mathf.Abs(Yaw)<.1f&&Mathf.Abs(turned+negAt)<1f&&drift<.5f&&maxStep<12f&&Stock,"from "+negAt+" turned "+turned+", largest step in one frame "+maxStep+", the screen centre moved "+drift);
    keepCamera=true;   // from here a new session finds the camera as the last one left it: north has to be the plugin's doing
    CameraFreeRotate.SetEnabled(true); Look(new Vector3(800,0,500),.3f); TurnTo(170); Ticks(); var fp=cam.transform.position; float fy=Yaw;
    CameraFreeRotate.SetEnabled(false); Save("immediately after disabling"); CameraFreeRotate.SetEnabled(true);
    CameraView.TryParse(File.ReadAllText(CameraPersist.FileFor("immediately after disabling")),out var disabledView);
    Check("saving before the next sample after disabling keeps the position and drops the heading",disabledView!=null&&disabledView.Yaw==0f&&Near(Centre(),disabledView.Point));
    Save("free turned"); End(); Load("free turned"); Begin(); bool fresh=Stock; Start();
    Check("saved while turned right round: the same camera after the load, heading and all",fy>160&&Near(fp,cam.transform.position)&&Mathf.Abs(Mathf.DeltaAngle(fy,cam.transform.eulerAngles.y))<.01f&&Near(fp,behindPos,.5f)&&Near(fp,firstShown,.5f),"yaw "+fy+" at "+fp.ToString("F3")+" -> yaw "+cam.transform.eulerAngles.y+" at "+cam.transform.position.ToString("F3")+", behind the loading screen "+behindPos.ToString("F3"));
    Check("the next session's mover starts as the game made it, and the load takes it over at once",fresh&&!Stock);
    Turn(0,180);
    Check("and the loaded heading stays",Mathf.Abs(Mathf.DeltaAngle(fy,Yaw))<.01f&&!Stock,"yaw "+Yaw);
    End(); Load("free turned"); Begin(); StartCinematic(); Start();
    Check("a cinematic running at load keeps the game's rotation limit",Stock&&Mathf.Abs(Yaw)<.1f,"yaw "+Yaw);
    Save("resuming cinematic");
    CameraView.TryParse(File.ReadAllText(CameraPersist.FileFor("resuming cinematic")),out var deferredView);
    Check("saving again during the cinematic keeps the loaded heading",deferredView!=null&&Mathf.Abs(Mathf.DeltaAngle(fy,deferredView.Yaw))<.01f);
    Set(seq,"currentPlayingSequence",-1); Turn(0,240);
    Check("the loaded heading returns once the cinematic ends",!Stock&&Mathf.Abs(Mathf.DeltaAngle(fy,Yaw))<.5f,"yaw "+Yaw);
    Ticks(); var oc=Centre(); Save("old file"); { var of=CameraPersist.FileFor("old file"); var ot=File.ReadAllText(of).Trim(); File.WriteAllText(of,ot.Substring(0,ot.LastIndexOf(','))+"\n"); } End(); Load("old file"); Begin(); Start();
    Check("a view file from before the heading was kept: the same point at the centre, facing north",Near(oc,Centre())&&Mathf.Abs(cam.transform.eulerAngles.y)<.01f,"centre "+oc+" -> "+Centre()+" yaw "+cam.transform.eulerAngles.y);
    Turn(0,20); CameraFreeRotate.SetEnabled(false); Turn(0,1);
    Check("switched off without a turn: the mover is given back at once",Stock);
    CameraFreeRotate.SetEnabled(true); TurnTo(120); Ticks(); var sc=Centre(); float sy=Yaw; Save("turned, then off"); CameraFreeRotate.SetEnabled(false); End(); Load("turned, then off"); Begin(); Start();
    Check("saved turned, loaded with free rotation off: the same point at the centre, facing north, the game's own mover",sy>110&&Near(sc,Centre(),.5f)&&Mathf.Abs(cam.transform.eulerAngles.y)<.01f&&Stock,"saved at yaw "+sy+", centre "+sc+" -> "+Centre()+" yaw "+cam.transform.eulerAngles.y);
    CameraFreeRotate.SetEnabled(true); TurnTo(120); float ny=Yaw; End(); Written("no view"); Load("no view"); Begin(); bool fresh2=Stock; float inherited=cam.transform.eulerAngles.y; Start();
    Check("a session with no saved view, after a turned one: the capital, facing north",ny>110&&inherited>20&&AtCapital()&&Mathf.Abs(cam.transform.eulerAngles.y)<.01f&&fresh2&&!Stock,"left at "+ny+", the new session's camera began at "+inherited+", now "+cam.transform.eulerAngles.y+" "+S(Centre()));
    Check("the capital is already centered behind the loading screen after a turned session",Near(Capital,behindCentre,.5f),behindCentre.ToString("F3"));
    keepCamera=false;
    Check("switched on again: the config file says so, and names no key",File.ReadAllText(cf.ConfigFilePath).Contains("FreeCameraRotation = true")&&File.ReadAllText(cf.ConfigFilePath).Contains("CameraFaceNorthKey = None"));
    Look(new Vector3(600,0,400),.25f); Ticks(); var keep=cam.transform.position; Set(seq,"currentPlayingSequence",0); Look(new Vector3(1700,0,200),.05f); Ticks(); Save("cinematic"); End(); Load("cinematic"); Begin(); Start(sample: false);
    Check("saved during a cinematic: the player's own last view",Near(keep,cam.transform.position),S(cam.transform.position));
    Save("at once"); End(); Load("at once"); Begin(); Start(); Check("loaded and saved again before the first capture",Near(keep,cam.transform.position),S(cam.transform.position));
    Look(new Vector3(650,0,450),.35f); Ticks(); Save("quick-save"); End(); Written("quick-save"); Load("quick-save"); Begin(); Start(); Check("the save overwritten without HAF: the old view is not used",AtCapital(),S(Centre()));
    Look(new Vector3(650,0,450),.35f); Ticks(); Save("same-second"); End();
    var written=(DateTime)Get(ReadDescriptor("same-second"),"DateTime");
    Written("same-second",written.AddTicks(1)); Load("same-second"); Begin(); Start();
    Check("two same-campaign saves in the same second: the old view is not used",AtCapital(),S(Centre()));
    var precise=written.AddTicks(123);
    Written("xml",precise,".xml");
    Check("the XML descriptor also retains sub-second timestamps",(DateTime)Get(ReadDescriptor("xml",".xml"),"DateTime")==precise);
    Look(new Vector3(650,0,450),.35f); Ticks(); Save("quick-save"); Plugin.PersistCameraView.Value=false; Look(new Vector3(1200,0,700),.35f); Save("quick-save"); Plugin.PersistCameraView.Value=true; End(); Load("quick-save"); Begin(); Start(); Check("the save overwritten with the switch off: the old view is not used",AtCapital(),S(Centre()));
    Look(new Vector3(650,0,450),.35f); Ticks(); Save("quick-save"); Look(new Vector3(1200,0,700),.35f); Ticks(); Save("quick-save"); End(); Load("quick-save"); Begin(); Start(); Check("the save overwritten with HAF: the newer view",Near(new Vector3(1200,0,700),Centre(),.1f),S(Centre()));
    Look(new Vector3(650,0,450),.35f); Ticks(); Save("old format"); End(); Written("old format",default(DateTime)); Load("old format"); Begin(); Start(); Check("a save without a time: the capital",AtCapital(),S(Centre()));
    End(); Written("no such save"); Load("no such save"); Begin(); Start(); Check("a save without a file: the capital",AtCapital(),S(Centre()));
    End(); Load("mid map"); NewSandbox(); Begin(); Start(); Check("a load that was given up, then another sandbox with the same campaign: the capital",AtCapital(),S(Centre()));
    Look(new Vector3(650,0,450),.35f); Ticks(); Load("mid map"); Ticks(); Save("before startup");
    Check("an early save during reload has no snapshot from the previous presentation",!File.Exists(CameraPersist.FileFor("before startup")));
    End(); Begin(); Start();
    Look(new Vector3(650,0,450),.35f); Ticks(); Save("failed-save");
    var previous=File.ReadAllText(CameraPersist.FileFor("failed-save")); failSave=true;
    try { Save("failed-save"); } catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { }
    finally { failSave=false; }
    Check("a failed game save leaves the existing sidecar intact",File.ReadAllText(CameraPersist.FileFor("failed-save"))==previous);
    End(); Load("mid map"); Begin(); Start(); Check("and the save still opens on its view afterwards",!AtCapital()&&Near(new Vector3(700,0,500),Centre(),.1f),S(Centre()));
    End(); log.Clear(); File.WriteAllText(CameraPersist.FileFor("mid map"),"rubbish"); Load("mid map"); Begin(); Start(); Check("an unreadable file: the capital, and one warning",AtCapital()&&log.FindAll(l=>l.StartsWith("Warning")).Count==1,string.Join(" | ",log.ToArray()));
    End(); Plugin.PersistCameraView.Value=false; Load("closest"); Begin(); Start(); Check("switched off: the capital",AtCapital(),S(Centre())); var before=Directory.GetFiles(cfg+"/haf_state/camera").Length; Look(new Vector3(700,0,500),.4f); Ticks(); Save("off"); Check("switched off: no file written",Directory.GetFiles(cfg+"/haf_state/camera").Length==before); Plugin.PersistCameraView.Value=true;
    // The F8 box, in the running game. This game was loaded and started with the switch off; it is on again since the line above.
    Look(new Vector3(900,0,550),.4f); Ticks(); Save("back on"); End(); Load("back on"); Begin(); Start();
    Check("switched on in a game that was loaded with it off: the next save keeps its view",Near(new Vector3(900,0,550),Centre(),.1f),S(Centre()));
    Look(new Vector3(650,0,450),.35f); Ticks(); CameraPersist.SetEnabled(false); Look(new Vector3(1200,0,700),.35f); CameraPersist.SetEnabled(true); Save("off and on");
    Check("switched off and on: a save before the next capture keeps no view from before the switch",!File.Exists(CameraPersist.FileFor("off and on")));
    Ticks(); Save("off and on"); End(); Load("off and on"); Begin(); Start();
    Check("and after the next capture: the view of now",Near(new Vector3(1200,0,700),Centre(),.1f),S(Centre()));
    Look(new Vector3(650,0,450),.35f); Ticks(); File.SetAttributes(cf.ConfigFilePath,FileAttributes.ReadOnly); log.Clear();
    bool offSaved, onSaved, heldOff;
    try
    {
      offSaved = CameraPersist.SetEnabled(false);
      heldOff = !Plugin.PersistCameraView.Value;
      onSaved = CameraPersist.SetEnabled(true);
    }
    finally { File.SetAttributes(cf.ConfigFilePath,FileAttributes.Normal); }
    Save("locked config");
    Check("a config file that cannot be written: the switch works for the session, one warning each time, the sampled view dropped",
      !offSaved&&!onSaved&&heldOff&&Plugin.PersistCameraView.Value&&log.FindAll(l=>l.StartsWith("Warning")).Count==2&&!File.Exists(CameraPersist.FileFor("locked config")),string.Join(" | ",log.ToArray()));
    Ticks();
    bool toggleSaved = CameraPersist.SetEnabled(false); End(); Load("back on"); Begin(); Start(); Check("switched off in the running game: the next load opens on the capital",AtCapital(),S(Centre()));
    Check("the box writes the config file",toggleSaved&&File.ReadAllText(cf.ConfigFilePath).Contains("PersistCameraView = false"));
    End(); CameraPersist.SetEnabled(true); CameraPersist.SetEnabled(false); CameraPersist.SetEnabled(true);
    Check("switched with no game running: nothing thrown, and the switch holds",Plugin.PersistCameraView.Value);
    Load("back on"); CameraPersist.SetEnabled(false); Begin(); Start();
    Check("switched off after the save was read and before the game appeared: the capital",AtCapital(),S(Centre()));
    CameraPersist.SetEnabled(true); Look(new Vector3(650,0,450),.35f); Ticks();
    Save("disabled during save", () => CameraPersist.SetEnabled(false));
    Check("switching off during a save discards its captured view",!File.Exists(CameraPersist.FileFor("disabled during save")));
    CameraPersist.SetEnabled(true); Ticks();
    Save("re-enabled during save", () =>
    {
      CameraPersist.SetEnabled(false);
      CameraPersist.SetEnabled(true);
      Look(new Vector3(1200,0,700),.35f);
      Ticks();
    });
    Check("switching off and on during a save still discards its original view",!File.Exists(CameraPersist.FileFor("re-enabled during save")));
    Plugin.PersistCameraView.Value=false; Plugin.PersistCameraView.Value=true; Save("direct config change");
    Check("a live config change also invalidates the sampled view",!File.Exists(CameraPersist.FileFor("direct config change")));
    CheckIconRenderHooks(cf);
    Check("no error logged",log.FindAll(l=>l.StartsWith("Error")).Count==0,string.Join(" | ",log.FindAll(l=>l.StartsWith("Error")).ToArray()));
    o.WriteLine("a view file: "+File.ReadAllText(CameraPersist.FileFor("farthest")).Trim()); o.WriteLine("TOTAL checks "+checks+" failed "+fails); o.Close(); return fails==0?0:1;
  }
}
