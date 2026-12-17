using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ModAPI.Core;
using ShelteredAPI.UI;
using UnityEngine;

public class PadWitness : IModPlugin
{
    static string receipt;
    static bool trigger;
    static string key = "";
    static float x, y;
    static string source = "UI";
    static int down, up;
    static bool Key(KeyCode code, int frame)
    {
        return code.ToString().EndsWith("Button"+key) && frame == Time.frameCount;
    }

    public static bool GetKeyDown(KeyCode code) { return Key(code,down); }
    public static bool GetKeyUp(KeyCode code) { return Key(code,up); }
    public static bool GetKey(KeyCode code)
    {
        if(source=="arrow") return code==KeyCode.UpArrow && y>0 || code==KeyCode.DownArrow && y<0;
        return Key(code,Time.frameCount) && Time.frameCount >= down && Time.frameCount < up; }
    public static float GetAxis(string name)
    {
        return source=="UI" ? (name.EndsWith("UIhorizontal") ? x : name.EndsWith("UIvertical") ? y : 0) : 0;
    }
    public static float GetAxisRaw(string name)
    {
        if(name.EndsWith("Zoom")) return trigger ? -1 : 0;
        return name.EndsWith(source+"Horizontal") ? x : name.EndsWith(source+"Vertical") ? y : 0;
    }

    // Replace only Unity reads inside the game's Xbox implementation. Keep the real button mapping.
    public static IEnumerable<CodeInstruction> VirtualPad(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var op in instructions)
        {
            var method = op.operand as MethodInfo;
            if (method != null && method.DeclaringType == typeof(Input))
                op.operand = typeof(PadWitness).GetMethod(method.Name);
            yield return op;
        }
    }

    public void Initialize(IPluginContext context) {}
    public void Start(IPluginContext context)
    {
        if (Environment.GetEnvironmentVariable("SMM_PAD_FIXTURE") != Path.GetFullPath(context.GameRoot).TrimEnd(Path.DirectorySeparatorChar))
            throw new InvalidOperationException("Only run in the disposable gate directory.");
        Application.runInBackground = true;
        receipt = Path.Combine(context.GameRoot, "pad.txt");
        Log("start");
        var harmony = new Harmony("test.smm.pad");
        foreach (string name in new[]{"GetButtonDown","GetButtonUp","GetButtonHeld","GetInputAxis"})
            harmony.Patch(typeof(PlatformInput_XBoxOne).GetMethod(name,new[]{name=="GetInputAxis"?typeof(PlatformInput.MenuInputAxis):typeof(PlatformInput.MenuInputButton)}),
                null,null,new HarmonyMethod(typeof(PadWitness).GetMethod("VirtualPad")));
        var stub = new HarmonyMethod(typeof(PadWitness).GetMethod("VirtualPad"));
        harmony.Patch(typeof(PlatformInput_XBoxOne).GetMethod("UpdateInput"),null,null,stub);
        harmony.Patch(typeof(PlatformInput_XBoxOne).GetMethod("GetButtonDown",new[]{typeof(PlatformInput.InputButton)}),null,null,stub);
        harmony.Patch(typeof(PlatformInput_XBoxOne).GetMethod("GetInputAxisRaw",new[]{typeof(PlatformInput.InputAxis)}),null,null,stub);
        harmony.Patch(AccessTools.Method(typeof(ShelteredMenu).Assembly.GetType("ShelteredAPI.Harmony.PlatformInputKeybindPatches"),"MenuDirections"),null,null,stub);
        context.StartCoroutine(Watch(Run()));
    }
    static void Log(string s) { File.AppendAllText(receipt,s+Environment.NewLine); }
    static string Selected { get { return UICamera.selectedObject == null ? "-" : UICamera.selectedObject.name; } }
    static ShelteredMenu Menu { get { return (ShelteredMenu)typeof(ShelteredMenu).GetProperty("Top",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null,null); } }
    static string Focus { get { return Menu==null?"-":Menu.name+"/"+(Menu.Focused==null?"-":Menu.Focused.name); } }
    static void Check(bool ok,string step)
    {
        Log((ok?"OK ":"FAIL ")+step+" selected="+Selected+" focus="+Focus);
        if(!ok) throw new Exception(step);
    }
    IEnumerator Watch(IEnumerator test)
    {
        var steps=new Stack<IEnumerator>();
        steps.Push(test);
        while(steps.Count>0)
        {
            object value=null;
            try
            {
                if(!steps.Peek().MoveNext()){steps.Pop();continue;}
                value=steps.Peek().Current;
            }
            catch(Exception e){Log(e.ToString());Application.Quit();yield break;}
            if(value is IEnumerator) steps.Push((IEnumerator)value);
            else yield return value;
        }
        Log("PASS");Application.Quit();
    }
    static IEnumerator Tap(string k)
    {
        key=k;down=Time.frameCount+1;up=down+2;
        x=k=="L"?-1:k=="R"?1:0;y=k=="U"?1:k=="D"?-1:0;
        yield return null;yield return null;
        x=y=0;
        yield return null;yield return null;
        key="";
        yield return new WaitForSeconds(0.32f);
        Log(k+" "+Selected+" "+Focus);
    }
    static IEnumerator Ready<T>() where T:BasePanel
    {
        float start=Time.realtimeSinceStartup;
        for(;;)
        {
            T p=UnityEngine.Object.FindObjectOfType<T>();
            if(p!=null && p.IsShowing() && (bool)AccessTools.Field(typeof(T),"m_inputEnabled").GetValue(p))break;
            if(Time.realtimeSinceStartup-start>60)throw new Exception(typeof(T).Name+" "+Selected+" "+Focus);
            yield return null;
        }
        yield return new WaitForSeconds(0.5f);
    }
    static void Fixture(SlotSelectionPanel panel,SaveSlotButton slot)
    {
        var assembly=typeof(ShelteredMenu).Assembly;
        var type=assembly.GetType("ShelteredAPI.Saves.Paging.SlotSelectionVisibleSave");
        object row=Activator.CreateInstance(type,true);
        type.GetField("Button").SetValue(row,slot);
        type.GetField("DisplaySlotNumber").SetValue(row,1);
        type.GetField("ManifestSlotNumber").SetValue(row,1);
        type.GetField("StorageScenarioId").SetValue(row,"standard");
        type.GetField("Entry").SetValue(row,new ShelteredAPI.Saves.SaveEntry{absoluteSlot=1,name="Pad fixture",id="pad"});
        Array rows=Array.CreateInstance(type,1);rows.SetValue(row,0);
        foreach(var method in assembly.GetType("ShelteredAPI.Saves.Paging.SaveVerification").GetMethods())
            if(method.Name=="UpdateIcons" && method.GetParameters().Length==2) method.Invoke(null,new object[]{panel,rows});
    }
    static IEnumerator Dialog(string name, params object[] args)
    {
        var parent=Menu;
        var type=typeof(ShelteredMenu).Assembly.GetType("ShelteredAPI."+name,true);
        type.GetMethod("Show",BindingFlags.Static|BindingFlags.Public).Invoke(null,args);
        yield return new WaitForSeconds(0.4f);
        Check(Menu!=null && Menu!=parent && Menu.Focused!=null,name);
        if(name.EndsWith("ModColorPickerPanel"))
        {
            for(int i=0;i<3;i++)
            {
                yield return Tap("3");
                yield return Tap("0");
                Check(!Menu.HasFocus,"adjust color");
                yield return Tap("R");yield return Tap("1");
                Check(Menu.HasFocus,"back adjustment");
            }
        }
        yield return Tap("1");
        Check(Menu==parent,"back "+name);
    }

    IEnumerator Run()
    {
        yield return Ready<MainMenu>();
        PlatformInput.SetInputMethod(PlatformInput.InputType.Gamepad);
        yield return null;
        foreach(var mod in ModRuntime.LoadedMods) Log("mod "+mod.Id);
        Check(System.Linq.Enumerable.Count(ModRuntime.LoadedMods)==12,"eleven mods and witness");
        if(Menu!=null)yield return Tap("1");
        var mods=GameObject.Find("Button_Mods");
        Check(mods!=null,"button");
        var nav=mods.GetComponent<UIKeyNavigation>();
        Log("adjacent "+nav.onUp.name+" "+nav.onDown.name);
        UICamera.selectedObject=nav.onUp;
        yield return null;yield return null;
        Check(nav.onUp.name.Contains("Options") && nav.onDown.name.Contains(GameObject.Find("c__LeaderboardsButton")!=null ? "Leaderboard":"Credits"),"order");
        foreach(string device in new[]{"UI","DPad","Cursor","arrow"})
        {
        source=device;
        Log("input "+source);
        yield return Tap("D");Check(Selected==mods.name,"down Mods");
        yield return Tap("D");Check(Selected==nav.onDown.name,"down after Mods");
        yield return Tap("U");Check(Selected==mods.name,"up Mods");
        yield return Tap("U");Check(Selected==nav.onUp.name,"up before Mods");
        }
        source="UI";
        Check(ShelteredMenu.PreviousPrompt=="LB" && ShelteredMenu.NextPrompt=="RB","Xbox prompts");
        var hidden=new GameObject("Hidden menu");
        ShelteredMenu.Attach(hidden,delegate { throw new InvalidOperationException("expected close failure"); });
        hidden.SetActive(false);
        yield return null;
        var blocking=AccessTools.Property(typeof(ShelteredMenu),"Blocking");
        Check(!(bool)blocking.GetValue(null,null),"hidden menu releases input");
        hidden.SetActive(true);
        yield return Tap("1");
        Check(!hidden.activeSelf && !(bool)blocking.GetValue(null,null),"throwing back releases input");
        UnityEngine.Object.Destroy(hidden);

        // Exercise the actual Xbox Focus reads before LateUpdate with a live HUD target.
        var active=AccessTools.Field(typeof(UIPanelManager),"m_bInputActive");
        var panels=UIPanelManager.instance;
        bool wasActive=panels.IsGameInputActive();
        active.SetValue(panels,true);
        var hud=new GameObject("HUD command");
        int hits=0;
        ShelteredMenu.RegisterAction(hud,"HUD",delegate { hits++; });
        foreach(bool chord in new[]{false,true,false})
        {
            trigger=chord;
            yield return null;
            key="9";down=Time.frameCount+1;up=down+2;
            yield return null;
            Check(PlatformInput.GetButtonDown(PlatformInput.InputButton.Focus)==!chord &&
                PlatformInput.GetButtonDown(PlatformInput.InputButton.Focus)==!chord,"cursor and camera Focus chord="+chord);
            yield return null;
            Check((bool)blocking.GetValue(null,null)==chord,"HUD list chord="+chord);
            yield return null;yield return null;
            trigger=false;
            if(chord) yield return Tap("0");
        }
        Check(hits==1,"one HUD action");
        hud.SetActive(false);
        UnityEngine.Object.Destroy(hud);
        active.SetValue(panels,wasActive);
        hits=0;
        ShelteredMenu.RegisterAction(mods,"Fixture",delegate { hits++; });
        yield return Tap("9");yield return Tap("1");Check(hits==0 && Menu==null,"action B");
        yield return Tap("9");yield return Tap("0");Check(hits==1 && Menu==null,"action A");
        UICamera.selectedObject=nav.onUp;yield return null;yield return null;
        yield return Tap("D");yield return Tap("0");yield return new WaitForSeconds(1);
        Check(Menu!=null && Menu.Focused!=null,"Mods");
        var manager=Menu;
        var box=MessageBox.Show(MessageBoxButtons.YesNo_Buttons,"Popup fixture");
        yield return new WaitForSeconds(0.5f);
        Check(Menu==null,"native popup takes focus");
        var overlay=new GameObject("Overlay");
        var over=ShelteredMenu.Attach(overlay,delegate { overlay.SetActive(false); });
        yield return null;
        Check(Menu==over,"overlay above popup");
        yield return Tap("1");
        Check(!overlay.activeSelf && UIPanelManager.instance.GetTopPanel()==box,"B only dismisses overlay");
        UnityEngine.Object.Destroy(overlay);
        box.NoButtonPressed();
        yield return new WaitForSeconds(0.8f);
        Check(Menu==manager && Menu.HasFocus,"Mods resumes after popup");
        var first=Menu.Focused;
        yield return Tap("5");Check(!first.activeInHierarchy,"scroll mods RB");
        yield return Tap("4");Check(first.activeInHierarchy,"scroll mods LB");
        for(int i=0;i<24 && Menu.Focused!=first;i++)yield return Tap("3");
        Check(Menu.Focused==first,"first mod");
        yield return Tap("0");
        var seen=new HashSet<string>();
        while(!Focus.EndsWith("/SettingsButton") && seen.Add(Focus))
        {
            if(Focus.Contains("ModBtn_") && GameObject.Find("SettingsButton")==null)yield return Tap("0");
            yield return Tap("3");
        }
        Check(Focus.EndsWith("/SettingsButton"),"Settings entry");
        yield return Tap("0");Check(Menu!=manager && Menu.Focused!=null,"settings");
        yield return Tap("0");
        yield return Tap("R");yield return Tap("0");yield return Tap("2");yield return Tap("1");
        Check(Focus.EndsWith("/SearchInput"),"cancel search");
        string before=Focus;yield return Tap("3");Check(before!=Focus,"settings movement");
        yield return Tap("0");yield return Tap("1");Check(Focus.EndsWith("/SliderHit"),"cancel slider");
        yield return Tap("5");yield return Tap("4");yield return Tap("1");
        Check(Menu==manager,"back settings");yield return Tap("1");yield return new WaitForSeconds(1);
        Check(Menu==null,"back Mods");
        yield return Ready<MainMenu>();
        Action noop=delegate {};
        foreach(var mod in ModRuntime.LoadedMods)
        {
            if(mod.SettingsProvider == null) continue;
            yield return Dialog("UI.FieldManual.Panels.KeybindsPanelV2",mod);
            break;
        }
        yield return Dialog("UI.ShelteredKeybindConflictDialog","test","conflict","OK","Cancel",noop,noop);
        yield return Dialog("UI.LoadingTransitionRecoveryDialog","test","recovery");
        yield return Dialog("UI.Compatibility.ModColorPickerPanel",Color.white,new Action<Color>(delegate(Color c){}));
        yield return Dialog("Saves.Paging.VanillaMirrorConflictDialog",noop,noop,noop);
        yield return Dialog("Saves.Paging.SnapshotLoadWarningDialog",new ShelteredAPI.Saves.SaveEntry{absoluteSlot=1,name="Test"},1,noop,noop);
        UnityEngine.Object.FindObjectOfType<MainMenu>().OnPlayButtonPressed();
        yield return Ready<GameModeSelectionPanel>();
        UnityEngine.Object.FindObjectOfType<GameModeSelectionPanel>().OnSurvivalModeChosen();
        yield return Ready<SlotSelectionPanel>();
        var slots=UnityEngine.Object.FindObjectOfType<SlotSelectionPanel>();
        var slot=Array.Find(slots.GetComponentsInChildren<SaveSlotButton>(),s=>s.slotNumber==0);
        UICamera.selectedObject=slot.gameObject;
        yield return null;yield return null;
        Check(GameObject.Find("ModAPI_NextButton").GetComponent<UILabel>().text=="RB" && GameObject.Find("ModAPI_PrevButton").GetComponent<UILabel>().text=="LB","prompts");
        yield return Tap("5");if(Menu!=null)yield return Tap("1");
        var label=GameObject.Find("ModAPI_PageLabel").GetComponent<UILabel>();
        Check(label.text=="Page 2","RB "+label.text);
        yield return Tap("4");Check(label.text=="Page 1","LB "+label.text);
        Fixture(slots,slot);
        yield return Tap("L");Check(Selected.StartsWith("VerificationBtn"),"left verification");
        yield return Tap("R");Check(UICamera.selectedObject==slot.gameObject,"right slot");
        yield return Tap("L");yield return Tap("0");Check(Menu!=null && Menu.Focused!=null,"details");
        yield return Tap("1");Check(Menu==null,"back details");
        yield return Tap("R");Check(UICamera.selectedObject==slot.gameObject,"restore focus");
        var paths=typeof(ShelteredMenu).Assembly.GetType("ShelteredAPI.Saves.DirectoryProvider");
        string dir=(string)paths.GetMethod("SlotRoot").Invoke(null,new object[]{"standard",1,false});
        string path=Path.Combine(dir,"manifest.json");
        if(!Path.GetFullPath(path).StartsWith(Path.GetDirectoryName(receipt)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)
            || File.Exists(path)) throw new Exception("Requires an empty isolated slot");
        Directory.CreateDirectory(dir);
        File.WriteAllText(path,"{\"lastLoadedMods\":[{\"modId\":\"fixture.missing\",\"version\":\"1\"}]}");
        Fixture(slots,slot);
        yield return Tap("L");Check(Selected.StartsWith("VerificationBtn"),"left mismatched");
        var archive=new GameObject("HistoryFixture");
        archive.transform.parent=slot.transform;
        archive.AddComponent<BoxCollider>();
        var bind=AccessTools.Method(typeof(ShelteredMenu).Assembly.GetType("ShelteredAPI.Saves.Paging.SlotMenuLink"),"Archive");
        var slotNav=slot.GetComponent<UIKeyNavigation>();
        var icon=slotNav.onLeft;
        var neighbor=new GameObject("Native neighbor");
        slotNav.onLeft=neighbor;
        bind.Invoke(null,new object[]{slot,archive});
        var other=neighbor.AddComponent<UIKeyNavigation>();
        bind.Invoke(null,new object[]{slot,archive});
        Check(other.onLeft==null && archive.GetComponent<UIKeyNavigation>()==null,"missing verification icon");
        slotNav.onLeft=icon;
        UnityEngine.Object.Destroy(neighbor);
        bind.Invoke(null,new object[]{slot,archive});
        yield return Tap("L");Check(Selected==archive.name,"left history");
        yield return Tap("R");Check(Selected.StartsWith("VerificationBtn"),"right history");
        yield return Tap("0");Check(Menu!=null && Menu.Focused!=null,"details mismatched");
        yield return Tap("1");yield return Tap("R");Check(UICamera.selectedObject==slot.gameObject,"right mismatched");
        yield return Tap("1");
        yield return new WaitForSeconds(1.5f);
        Check(slots==null || !slots.IsShowing(),"back slots");
        yield return Ready<GameModeSelectionPanel>();
        UnityEngine.Object.FindObjectOfType<GameModeSelectionPanel>().OnScenarioModeChosen();
        yield return Ready<ScenarioSelectionPanel>();
        var hub=GameObject.Find("ShelteredAPI_CustomScenarios_HubButton");
        var link=hub.GetComponent<UIKeyNavigation>();
        UICamera.selectedObject=link.onUp;
        yield return null;yield return null;
        yield return Tap("D");Check(UICamera.selectedObject==hub,"scenario hub");
        yield return Tap("U");Check(UICamera.selectedObject==link.onUp,"return from hub");
        yield return Tap("D");yield return Tap("0");yield return new WaitForSeconds(0.8f);
        Check(Menu!=null && Menu.Focused!=null,"open scenario browser");
        yield return Tap("1");Check(Menu==null,"close scenario browser");
    }
}
