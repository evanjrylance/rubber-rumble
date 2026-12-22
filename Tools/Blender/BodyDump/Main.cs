// Writes the comb-less fighter body for charkit.py. Run from Tools/Blender after changing FighterMeshBuilder:
//   dotnet run -c Release --project BodyDump -- body.bin && python3 BodyDump/pack.py body.bin
using System; using System.IO; using System.Linq; using Brawler; using UnityEngine;
namespace Brawler { public enum EyeState { Open, Squint, KO } }
static class P{ static void Main(string[] args){
 var sw=System.Diagnostics.Stopwatch.StartNew(); var m=FighterMeshBuilder.GetBodyData(false); Console.WriteLine($"{sw.ElapsedMilliseconds} ms verts {m.Vertices.Length} skin {m.Triangles[0].Length/3} accent {m.Triangles[1].Length/3}");
 using var w=new BinaryWriter(File.Create(args.Length>0?args[0]:"body.bin")); w.Write(m.Vertices.Length); w.Write(m.Triangles[0].Length); w.Write(m.Triangles[1].Length);
 foreach(var p in m.Vertices){w.Write(p.x);w.Write(p.y);w.Write(p.z);} foreach(var p in m.Normals){w.Write(p.x);w.Write(p.y);w.Write(p.z);}
 foreach(var b in m.Weights){w.Write(b.boneIndex0);w.Write(b.boneIndex1);w.Write(b.boneIndex2);w.Write(b.boneIndex3);} foreach(var b in m.Weights){w.Write(b.weight0);w.Write(b.weight1);w.Write(b.weight2);w.Write(b.weight3);}
 foreach(var t in m.Triangles) foreach(var i in t) w.Write(i);
}}
