using Godot;
using System;
using System.Collections.Generic;
using SecondLife;

// The camera projects a ground point back onto its original interaction coordinates.
public sealed partial class Waterfront : Node3D
{
    private const float Pitch=.75f;
    private static Vector3 Ground(Vector2 p)=>new((p.X-560)/40,0,(p.Y-350)/(40*Mathf.Sin(Pitch)));
    private readonly MultiMeshInstance3D[,] layers=new MultiMeshInstance3D[2,3];
    private readonly List<(Transform3D xf,Color color)>[] batch=[[],[],[]];
    private DirectionalLight3D sun=null!;
    private readonly MeshInstance3D riverSurface=new();
    private readonly ShaderMaterial waterMaterial=new();
    private int area=-1, stage=-1;
    private Vector2 last;
    private float step;
    public override void _Ready()
    {
        AddChild(new ColorRect{Position=new(0,110),Size=new(1120,390),ZIndex=-50,
            MouseFilter=Control.MouseFilterEnum.Ignore,
            Material=new ShaderMaterial{Shader=GD.Load<Shader>("res://Inkwash.gdshader")}});
        waterMaterial.Shader=GD.Load<Shader>("res://River.gdshader");
        riverSurface.Mesh=new PlaneMesh{Size=new(34,10),SubdivideWidth=64,SubdivideDepth=28};
        riverSurface.Position=new Vector3(0,.035f,8.5f);
        riverSurface.MaterialOverride=waterMaterial;
        AddChild(riverSurface);
        var camera=new Camera3D{Projection=Camera3D.ProjectionType.Orthogonal,Size=17.5f,
            Position=new(0,40*Mathf.Sin(Pitch),40*Mathf.Cos(Pitch)),Rotation=new(-Pitch,0,0),Current=true};
        AddChild(camera);
        sun=new DirectionalLight3D{Rotation=new(-.95f,-.58f,0),LightEnergy=1.05f,ShadowEnabled=true,
            DirectionalShadowMaxDistance=68,ShadowOpacity=.62f,LightColor=new Color("ffe3b3")};
        AddChild(sun);
        AddChild(new WorldEnvironment{Environment=new Godot.Environment{
            BackgroundMode=Godot.Environment.BGMode.Color,BackgroundColor=new Color("b4d4ca"),
            AmbientLightSource=Godot.Environment.AmbientSource.Color,AmbientLightColor=new Color("d2e4ef"),AmbientLightEnergy=.47f}});
        Mesh[] shapes=[new BoxMesh(),new SphereMesh{RadialSegments=10,Rings=5},new CylinderMesh{Height=1,RadialSegments=10,TopRadius=.34f,BottomRadius=.5f}];
        for(int a=0;a<2;a++) for(int i=0;i<3;i++)
        {
            var node=new MultiMeshInstance3D{MaterialOverride=new StandardMaterial3D{VertexColorUseAsAlbedo=true,Roughness=.93f},
                Multimesh=new MultiMesh{TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,UseColors=true,Mesh=shapes[i]}};
            AddChild(node);
            layers[a,i]=node;
        }
    }
    private void Part(Vector3 pos,Vector3 size,string color,int shape=0,float yaw=0,float tilt=0,float roll=0)
    {
        var basis=Basis.FromEuler(new Vector3(tilt,yaw,roll))*Basis.FromScale(size);
        batch[shape].Add((new Transform3D(basis,pos),new Color(color)));
    }
    private void Upload(int layer)
    {
        for(int i=0;i<3;i++)
        {
            var mesh=layers[layer,i].Multimesh;
            if(mesh.InstanceCount<batch[i].Count) mesh.InstanceCount=batch[i].Count+64;
            mesh.VisibleInstanceCount=batch[i].Count;
            for(int j=0;j<batch[i].Count;j++)
            {
                mesh.SetInstanceTransform(j,batch[i][j].xf);
                mesh.SetInstanceColor(j,batch[i][j].color);
            }
            batch[i].Clear();
        }
    }
    private void House(Vector3 origin,float turn,string roof,bool open)
    {
        Vector3 P(float x,float y,float z)=>origin+new Vector3(x,y,z).Rotated(Vector3.Up,turn);
        Part(P(0,.15f,0),new(5.4f,.3f,3.5f),"90867a",0,turn);
        Part(P(0,1.35f,0),new(4.8f,2.5f,2.8f),"f2dfba",0,turn);
        for(int i=-2;i<=2;i++)
        {
            float x=i*1.08f;
            Part(P(x,1.4f,1.59f),new(.14f,2.7f,.16f),"713d2c",0,turn);
            if(i==2) continue;
            Part(P(x+.54f,1.34f,1.45f),new(.98f,2,.08f),open?"3e3329":"875d43",0,turn);
            for(int j=0;j<4;j++) Part(P(x+.16f+j*.24f,1.62f,1.5f),new(.04f,1.2f,.04f),"cd9760",0,turn);
        }
        for(int j=0;j<3;j++) Part(P(0,.05f+j*.08f,2.12f-j*.18f),new(2.8f,.13f,.32f),"b5a999",0,turn);
        for(int k=-1;k<=1;k+=2)
        {
            Part(P(0,3.04f,k*1.08f),new(5.98f,.19f,2.5f),roof,0,turn,k*.425f);
            for(int i=-14;i<=14;i++)
                Part(P(i*.21f,3.15f,k*1.08f),new(.06f,.08f,2.48f),"496261",0,turn,k*.425f);
            Part(P(0,2.56f,k*2.22f),new(6.15f,.16f,.17f),"294247",0,turn);
            Part(P(k*2.9f,2.7f,2.22f),new(.8f,.15f,.18f),roof,0,turn,0,k*.34f);
            Part(P(k*1.9f,2.12f,1.98f),new(.37f,.56f,.37f),"e44d28",1);
            Part(P(k*1.9f,1.75f,1.98f),new(.08f,.25f,.08f),"dc9b37",2);
        }
        Part(P(0,3.64f,0),new(6.2f,.21f,.22f),"203c42",0,turn);
        Part(P(0,2.18f,1.88f),new(1.72f,.45f,.09f),"623e29",0,turn);
    }
    private void Landscape(World w)
    {
        area=w.Location;
        bool river=area is 0 or 7;
        var rng=new Random(731+area);
        float R()=>rng.NextSingle();
        Part(new(0,-.55f,0),new(40,1,34),area==6?"acae57":"a1b378");
        Part(new(0,-.025f,1),new(36,.05f,10),"c5af87");
        for(int i=0;i<210;i++)
            Part(new(R()*32-16,.005f,R()*9-3.7f),new(.16f+R()*.5f,.01f,.04f+R()*.15f),i%2==0?"bea578":"e5cd9f",0,R()*.2f);
        // Worn granite paving follows the lane between the shop fronts and quay.
        string[] stones=["b6ac98","bfb79f","a5a599","c7b99f","aaa89c"];
        var paving=new Random(510+area);
        if(area!=6) for(int row=0;row<7;row++)
            for(int col=-14;col<=14;col++)
            {
                float x=col*1.16f+row%2*.58f;
                float z=-1.85f+row*.56f+.39f*Mathf.Sin(.32f*x);
                Part(new(x,.011f,z),new(1.139f,.023f,.535f),stones[paving.Next(stones.Length)],0,
                    -.108f*Mathf.Cos(.32f*x));
            }
        riverSurface.Visible=river;
        if(river)
        {

            for(int i=0;i<68;i++)
            {
                float x=paving.NextSingle()*31-15;
                if(x is >-9 and <-5) continue;
                float z=3.92f+paving.NextSingle()*.58f;
                Part(new(x,.085f,z),new(.26f,.043f,.22f),i%2==0?"578662":"326753",1);
                if(i%5==0) Part(new(x,.154f,z),new(.108f,.145f,.108f),"ec9a97",1);
            }
            for(int i=-16;i<17;i++) Part(new(i,.02f,3.5f),new(.97f,.3f,.55f),"978977",0,R()*.1f);
            for(int i=0;i<14;i++) Part(new(-7,.19f,3+i*.32f),new(3,.14f,.3f),i%2==0?"97623f":"b17b52");
            for(int i=0;i<6;i++) Part(new(-8.35f+i%2*2.7f,.35f,3+i/2*1.6f),new(.24f,1,.24f),"5d4636",2);
        }
        if(area==2)
            for(int j=0;j<5;j++)
            {
                var stall=new Vector3(-12+j*6,.1f,-4.2f);
                for(int k=0;k<9;k++)
                    Part(stall+new Vector3((k-4)*.42f,2.1f,.6f),new(.425f,.08f,2.5f),
                        k%2==0?"e5bd7d":(j%2==0?"a04932":"37716c"),0,0,.19f);
                for(int k=-1;k<=1;k+=2) Part(stall+new Vector3(k*1.7f,1,.65f),new(.1f,2.15f,.12f),"6d4431");
                Part(stall+new Vector3(0,.5f,.85f),new(3.5f,.75f,1),"915d3a");
                for(int k=0;k<23;k++) Part(stall+new Vector3(R()*3-1.5f,1+.1f*R(),R()*.62f+.5f),
                    new(.22f,.22f,.22f),k%2==0?"e4a434":"c34320",1);
            }
        if(area<6)
            for(int j=0;j<4;j++) House(new(-10.7f+j*7.05f,0,-5.35f+R()*.6f),j%2==0?.35f:-.31f,
                area==2?"8d4636":"30484c",true);
        if(area==6)
            for(int j=0;j<28;j++) Part(new(j-14,.09f,-6),new(.78f,.32f,5),"c4a840",0,.25f);
        for(int i=0;i<19;i++)
        {
            float x=R()*32-16,z=i<14?-7.5f-R()*3: -3.5f+R()*.5f;
            if(i>=14) x=-14+(i-14)*7;
            Part(new(x,1,z),new(.25f,3,.25f),"69472e",2);
            if(i>=14 && i%2==0)
                for(int j=0;j<20;j++)
                {
                    float x0=x+1.26f*Mathf.Sin(j*2.4f);
                    float z0=z+Mathf.Cos(j*2.4f);
                    for(int n=0;n<6;n++)
                        Part(new(x0+.12f*Mathf.Sin(n*.7f+j),2.94f-n*.31f,z0),new(.128f,.44f,.13f),
                            n%2==0?"557c42":"80a748",1);
                }
            for(int j=0;j<17;j++)
                Part(new(x+R()*2.4f-1.2f,2.2f+R()*1.7f,z+R()*1.6f-.8f),new(1.4f,.95f,1.46f),
                    i%4==0?(j%2==0?"d98834":"c45e29"):(j%2==0?"548351":"3b694d"),1);
        }
        if(area is 0 or 1 or 2 or 3)
        {
            for(int i=0;i<3;i++)
            {
                float x=-10+i*9;
                Part(new(x,1.38f,-3.85f),new(.07f,2.76f,.07f),"593b24");
                Part(new(x+.49f,2.67f,-3.85f),new(1.25f,.075f,.075f),"503424");
                Part(new(x+.62f,2,-3.85f),new(.87f,1.24f,.06f),area==1?"33695c":"9d3825");
                Part(new(x+.62f,2,-3.8f),new(.42f,.42f,.03f),"e4c374",0,0,0,.785f);
            }
        }
        for(int j=0;j<8;j++)
        {
            var p=new Vector3(-12.5f+(j%4)*.7f,.32f,-2.25f+j/4*.74f);
            Part(p,new(.65f,.64f,.65f),"ab7047",0,.14f);
            Part(p,new(.08f,.67f,.68f),"734931",0,.14f);
        }
        stage=0;
        foreach(var b in w.Buildings) if(b.Site==area)
        {
            stage+=b.Progress;
            if(b.Complete) House(new(10,0,-3),-.4f,"904331",true);
            else for(int j=0;j<b.Progress;j++) Part(new(9+j,1,-2),new(.2f,2,.2f),"946441");
        }
        Upload(0);
    }
    private static readonly string[] Coats=["426b70","a56745","2d595b","886451","536480","676e46","905551","6d817d"];
    private readonly List<CitizenRig> rigs=[];
    private int slot;
    private float facing=.42f;
    private void Figure(Vector2 screen,int id,float t,bool hero,bool walking,bool hat,string activity)
    {
        if(slot==rigs.Count)
        {
            var rig=new CitizenRig();
            AddChild(rig);
            rig.Bind();
            rigs.Add(rig);
        }
        var actor=rigs[slot++];
        float yaw=hero?facing:Mathf.Sin(id*14.173f)*1.6f;
        actor.Animate(hero?step:t*8+id,t+id*.41f,yaw,walking,activity);
        var root=new Transform3D(Basis.Identity.Scaled(Vector3.One*(hero?1.17f:.94f+.035f*(id%5))),Ground(screen));
        if(screen.Y>430 && screen.X is >=225 and <=335) root.Origin.Y=.26f;
        void Skin(int joint,Vector3 local,Vector3 size,string tint,int shape=0,float roll=0)
        {
            var transform=root*actor.Pose[joint]*new Transform3D(new Basis(Vector3.Back,roll)*Basis.FromScale(size),local);
            batch[shape].Add((transform,new Color(tint)));
        }
        string coat=hero?"b73620":Coats[(id*13+id/8)%Coats.Length];
        string trim=hero?"edb052":"dfc997";
        for(int k=-1;k<=1;k+=2)
        {
            int bone=k<0?CitizenRig.Left:CitizenRig.Right;
            Skin(bone,new(0,-.095f,0),new(.17f,.24f,.16f),coat,2);
            Skin(bone+1,new(0,-.11f,0),new(.13f,.22f,.13f),"473e37",2);
            Skin(bone+2,new(0,0,.04f),new(.16f,.13f,.27f),"2e2929",1);
            Skin(bone+3,new(0,-.09f,0),new(.17f,.235f,.19f),coat,2);
            Skin(bone+4,new(0,-.08f,0),new(.19f,.2f,.19f),coat,2);
            Skin(bone+4,new(0,-.165f,0),new(.19f,.04f,.19f),trim,2);
            Skin(bone+5,Vector3.Zero,new(.11f,.126f,.12f),"ecb486",1);
        }
        Skin(0,new(0,-.11f,0),new(.49f,.33f,.39f),coat,2);
        Skin(0,new(0,-.265f,0),new(.49f,.027f,.395f),trim,2);
        Skin(1,new(0,.1f,0),new(.43f,.39f,.36f),coat,2);
        Skin(1,new(0,-.038f,0),new(.428f,.095f,.354f),"443528",2);
        Skin(1,new(.062f,.12f,.157f),new(.05f,.30f,.036f),trim,0,.57f);
        Skin(1,new(-.07f,.181f,.135f),new(.053f,.18f,.036f),trim,0,-.7f);
        Skin(2,new(0,.07f,0),new(.412f,.45f,.399f),"edb589",1);
        for(int k=-1;k<=1;k+=2)
            Skin(2,new(k*.083f,.066f,.182f),new(.034f,.048f,.025f),"322522",1);
        Skin(2,new(0,.171f,-.045f),new(.44f,.36f,.43f),"302727",1);
        Skin(2,new(0,.37f,-.07f),new(.18f,.19f,.18f),"302727",1);
        if(hero) Skin(2,new(0,.325f,-.067f),new(.22f,.04f,.21f),trim,2);
        if(hat) Skin(2,new(0,.30f,0),new(.77f,.175f,.78f),"c99b4d",2);
        if(activity is "施工" or "采石" or "修磨")
        {
            Skin(CitizenRig.Right+5,new(0,.04f,.135f),new(.04f,.04f,.44f),"845530");
            Skin(CitizenRig.Right+5,new(0,.04f,.32f),new(.09f,.235f,.11f),"59565a");
        }
        if(activity is "搬运" or "卸货")
        {
            Skin(1,new(0,.13f,.345f),new(.4f,.29f,.32f),"a26841");
            Skin(1,new(0,.13f,.345f),new(.045f,.31f,.34f),"e6b879");
        }
        if(activity=="代班")
            Skin(CitizenRig.Right+5,new(0,.07f,.1f),new(.22f,.18f,.21f),"558a80",1);
    }
    public void Render(World w,Dictionary<int,Vector2> positions,Vector2 player,float t)
    {
        Visible=!w.Asleep && !w.Deceased;
        if(!Visible) return;
        int built=0;
        foreach(var b in w.Buildings) if(b.Site==w.Location) built+=b.Progress;
        if(area!=w.Location || built!=stage) Landscape(w);
        sun.LightEnergy=.17f+.47f*Math.Max(0,Mathf.Sin((w.Seconds%3600-750)*Mathf.Pi/2000));
        waterMaterial.SetShaderParameter("phase",t);
        waterMaterial.SetShaderParameter("daylight",Mathf.Clamp(sun.LightEnergy*1.55f,.43f,1f));
        slot=0;
        foreach(var (id,point) in positions)
        {
            var actor=w.People[id];
            string action=actor.Doing=="营业"?actor.Plan switch {
                "修磨" or "施工" or "采石"=>actor.Plan,
                _ when actor.Trade=="脚夫"=>"搬运",
                _=>actor.Doing
            }:actor.Doing;
            Figure(point,id,t,false,actor.Doing=="赶路",id%3!=0 && actor.Trade is "船家" or "农户" or "脚夫",action);
        }
        if(last!=player)
        {
            var delta=Ground(player)-Ground(last);
            if(last!=Vector2.Zero) facing=Mathf.Atan2(delta.X,delta.Z);
            step+=delta.Length()*Mathf.Tau/1.02f;
        }
        Figure(player,0,t,true,last!=player,false,"");

        last=player;
        if(area is 0 or 7)
        {
            var boat=new Vector3(Mathf.Sin(t*.062f)*8,.31f+.04f*Mathf.Sin(t*2),5.17f);
            Part(boat,new(4.3f,.52f,1.16f),"673c29",1);
            Part(boat+new Vector3(0,.25f,0),new(3.75f,.09f,1.05f),"ba7943");
            for(int k=-1;k<=1;k+=2)
                Part(boat+new Vector3(1.85f*k,.33f,0),new(.96f,.18f,.88f),"74442c",0,0,0,k*.33f);
            Part(boat+new Vector3(-1.2f,.8f,.2f),new(.06f,1.35f,.06f),"754627",0,0,0,-.21f);
            Part(boat+new Vector3(-1.03f,1.45f,.2f),new(.23f,.35f,.23f),"da4022",1);
            Part(boat+new Vector3(.2f,.44f,0),new(1.55f,1.2f,1.12f),"c28a41",1);
            for(int i=0;i<4;i++)
                Part(boat+new Vector3(-.42f+i*.38f,.44f,0),new(.07f,1.24f,1.17f),"6c442a",1);
            for(int i=0;i<9;i++)
                Part(boat+new Vector3(-2.15f-i*.205f,-.24f+Mathf.Sin(i+t)*.012f,Mathf.Sin(t+i)*.3f),
                    new(.26f,.026f,.06f),"9acca9",1);
        }
        Upload(1);
    }
}
