using System; using System.Collections.Generic;
namespace UnityEngine {
public struct Vector2{public float x,y;public Vector2(float a,float b){x=a;y=b;} public static Vector2 operator+(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);public static Vector2 operator*(Vector2 a,float b)=>new(a.x*b,a.y*b);}
public struct Vector4{public float x,y,z,w;public Vector4(float a,float b,float c,float d){x=a;y=b;z=c;w=d;}}
public struct Vector3:IEquatable<Vector3>{public float x,y,z;public Vector3(float a,float b,float c=0){x=a;y=b;z=c;}
public float this[int i]{get=>i==0?x:i==1?y:z;set{if(i==0)x=value;else if(i==1)y=value;else z=value;}}
public static Vector3 zero=>default;public static Vector3 one=>new(1,1,1);public static Vector3 up=>new(0,1,0);public static Vector3 down=>new(0,-1,0);public static Vector3 right=>new(1,0,0);public static Vector3 forward=>new(0,0,1);
public float sqrMagnitude=>x*x+y*y+z*z;public float magnitude=>MathF.Sqrt(sqrMagnitude);public Vector3 normalized{get{var m=magnitude;return m>1e-5f?this/m:zero;}}
public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);public static Vector3 operator-(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);public static Vector3 operator-(Vector3 a)=>new(-a.x,-a.y,-a.z);
public static Vector3 operator*(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);public static Vector3 operator*(float b,Vector3 a)=>a*b;public static Vector3 operator/(Vector3 a,float b)=>new(a.x/b,a.y/b,a.z/b);
public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;public static Vector3 Cross(Vector3 a,Vector3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*t;public bool Equals(Vector3 o)=>x==o.x&&y==o.y&&z==o.z;public override int GetHashCode()=>HashCode.Combine(x,y,z);public override string ToString()=>$"({x:F3},{y:F3},{z:F3})";
public static Vector3 Min(Vector3 a,Vector3 b)=>new(MathF.Min(a.x,b.x),MathF.Min(a.y,b.y),MathF.Min(a.z,b.z));public static Vector3 Max(Vector3 a,Vector3 b)=>new(MathF.Max(a.x,b.x),MathF.Max(a.y,b.y),MathF.Max(a.z,b.z));}
public static class Mathf{public const float PI=MathF.PI,Deg2Rad=PI/180;public static float Sin(float a)=>MathF.Sin(a);public static float Cos(float a)=>MathF.Cos(a);public static float Max(float a,float b)=>MathF.Max(a,b);public static float Clamp01(float a)=>a<0?0:a>1?1:a;public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);}
public struct BoneWeight{public int boneIndex0,boneIndex1,boneIndex2,boneIndex3;public float weight0,weight1,weight2,weight3;}
public struct Matrix4x4{public static Matrix4x4 Translate(Vector3 v)=>default;}
public class Mesh{public string name;public Vector3[] vertices,normals;public Vector4[] tangents;public Vector2[] uv;public BoneWeight[] boneWeights;public Matrix4x4[] bindposes;public int subMeshCount;public void SetTriangles(int[] t,int i){}public void RecalculateBounds(){}}
}
