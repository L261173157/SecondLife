using Godot;
using System;

// Rigid skinning: each visible garment segment follows one bone.
// The joint matrices are submitted in shared MultiMesh batches.
public sealed partial class CitizenRig:Skeleton3D
{
    public const int Hip=0,Spine=1,Head=2,Left=3,Right=9;
    public readonly Transform3D[] Pose=new Transform3D[15];
    public void Bind()
    {
        void Joint(string name,int parent,Vector3 offset)
        {
            int i=AddBone(name);
            if(parent>=0) SetBoneParent(i,parent);
            SetBoneRest(i,new Transform3D(Basis.Identity,offset));
        }
        Joint("pelvis",-1,new(0,.50f,0));
        Joint("spine",Hip,new(0,.08f,0));
        Joint("head",Spine,new(0,.35f,0));
        foreach(int side in new[]{-1,1})
        {
            int start=side<0?Left:Right;
            string suffix=side<0?"_L":"_R";
            Joint("thigh"+suffix,Hip,new(side*.095f,0,0));
            Joint("shin"+suffix,start,new(0,-.215f,0));
            Joint("shoe"+suffix,start+1,new(0,-.215f,0));
            Joint("arm"+suffix,Spine,new(side*.185f,.21f,0));
            Joint("forearm"+suffix,start+3,new(0,-.19f,0));
            Joint("hand"+suffix,start+4,new(0,-.18f,0));
        }
        ResetBonePoses();
    }
    public void Animate(float phase,float t,float yaw,bool walk,string activity)
    {
        float swing=walk?Mathf.Sin(phase):0;
        bool carrying=activity is "卸货" or "搬运";
        bool seated=!walk && activity is "歇息" or "熟睡";
        bool striking=!walk && activity is "修磨" or "施工" or "采石";
        float lift=striking?.5f+.5f*Mathf.Cos(4.55f*t):0;
        float bow=striking?.38f*(1-lift):seated?.25f:0;
        float serve=activity is "营业" or "代班" or "帮工" ? Math.Max(0,Mathf.Cos(.9f*t)) : 0;
        SetBonePosePosition(Hip,new(0,(seated?.30f:.5f)+(walk?.026f*Mathf.Abs(swing):.008f*Mathf.Sin(t*2)),0));
        SetBonePoseRotation(Hip,new Quaternion(Vector3.Up,yaw+.055f*swing));
        SetBonePoseRotation(Spine,Quaternion.FromEuler(new(bow+(carrying?.15f:serve*.1f),-.13f*swing,.025f*swing)));
        SetBonePoseRotation(Head,Quaternion.FromEuler(new(.04f*Mathf.Sin(t*1.6f),.17f*Mathf.Sin(t*.63f),0)));
        for(int k=-1;k<=1;k+=2)
        {
            int i=k<0?Left:Right;
            float knee=seated?1.52f:walk?.62f*Math.Max(0,k*Mathf.Cos(phase)):.035f;
            float thigh=seated?-1.42f:k*swing*.54f-knee*.48f;
            SetBonePoseRotation(i,new Quaternion(Vector3.Right,thigh));
            SetBonePoseRotation(i+1,new Quaternion(Vector3.Right,knee));
            SetBonePoseRotation(i+2,new Quaternion(Vector3.Right,-thigh-knee));
            float reach=seated?.52f:carrying?1:k>0?serve:0;
            SetBonePoseRotation(i+3,Quaternion.FromEuler(new((striking && k>0?-1.03f-lift*1.43f:-reach*.80f)-k*swing*.43f,0,k*.16f)));
            SetBonePoseRotation(i+4,new Quaternion(Vector3.Right,-.15f-reach*.88f-(striking && k>0?.42f:0)));
        }
        for(int i=0;i<Pose.Length;i++) Pose[i]=GetBoneGlobalPose(i);
    }
}
