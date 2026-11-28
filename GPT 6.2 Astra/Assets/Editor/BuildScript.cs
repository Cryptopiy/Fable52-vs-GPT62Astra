using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using WarStrategy;

public static class BuildScript
{
    public static void CoreSmoke()
    {
        var m=new BattleMap(C.Small,C.SmallSeed);
        var w=new World(m);w.Judge=false;
        int tank=w.Spawn(Kind.Tank,0,m.Starts[0]+Vector2.right*35);
        int enemy=w.Spawn(Kind.APC,1,m.Starts[0]+Vector2.right*92);
        w.Fog.Update(w.S,true);Vector2 initial=w.S.E[tank].P;
        for(int i=0;i<100;i++){w.Nav.Work();w.Step();}
        if(w.S.E[enemy].Alive||w.Guns.Fired==0)throw new Exception("Core duel did not resolve");
        w.S.Give(tank,new Instruction(Order.Move,initial+Vector2.up*105));
        for(int i=0;i<160;i++){w.Nav.Work();w.Step();}
        if(Vector2.Distance(initial,w.S.E[tank].P)<60)throw new Exception("Core movement failed");
        Debug.Log("PASS core · terrain, targeting, damage, movement and navigation");
    }
    public static void Build()
    {
        string root=Directory.GetParent(Application.dataPath).Parent.FullName;
        string dir=Path.Combine(root,"Build");Directory.CreateDirectory(dir);
        PlayerSettings.productName="War Strategy";PlayerSettings.companyName="War Strategy";
        PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.defaultScreenWidth=1280;PlayerSettings.defaultScreenHeight=720;
        PlayerSettings.runInBackground=true;
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/Scenes/SampleScene.unity"},
            locationPathName=Path.Combine(dir,"War Strategy.exe"),target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
        if(report.summary.result!=BuildResult.Succeeded||report.summary.totalErrors>0)throw new Exception("Windows build failed: "+report.summary.result);
        foreach(string asset in new[]{"Assets/Resources/WarSurface.shader","Assets/Resources/FieldSky.shader","Assets/Resources/OrderLines.shader","Assets/Resources/FieldEffects.shader"}){
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(asset);if(shader==null||ShaderUtil.ShaderHasError(shader))throw new Exception("Shader compilation failed for "+asset);}
        Debug.Log("Windows player verified by BuildPipeline: "+report.summary.totalSize+" bytes");
    }
    public static void SystemsSmoke()
    {
        int failed=0;SystemChecks.EconomyAndFog((pass,name)=>{Debug.Log((pass?"PASS ":"FAIL ")+name);if(!pass)failed++;});
        if(failed!=0)throw new Exception("System checks failed: "+failed);
    }
    public static void AISmoke()
    {
        int failures=0;Action<bool,string> check=(p,n)=>{Debug.Log((p?"PASS ":"FAIL ")+n);if(!p)failures++;};
        SystemChecks.EconomyAndFog(check);AiChecks.Adapt(Kind.Bomber,100,check);AiChecks.Adapt(Kind.Tank,80,check);AiChecks.Adapt(Kind.Battleship,60,check);
        if(failures>0)throw new Exception("Milestone checks failed: "+failures);
    }
    public static void CoastSmoke()
    {
        int failures=0;AiChecks.CoastalCampaign((p,n)=>{Debug.Log((p?"PASS ":"FAIL ")+n);if(!p)failures++;});
        if(failures>0)throw new Exception("Coastal campaign checks failed");
    }
}
