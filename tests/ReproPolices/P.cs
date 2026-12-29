using System;using System.Threading;using System.Runtime.CompilerServices;using SkiaSharp;
class P{
 [MethodImpl(MethodImplOptions.NoInlining)] static byte[] Actuel(SKTypeface t){ var a=t.OpenStream(); var n=a.Length; var b=new byte[n]; a.Read(b,n); return b;}
 [MethodImpl(MethodImplOptions.NoInlining)] static byte[] Sur(SKTypeface t){ using(var a=t.OpenStream()){ var n=a.Length; var b=new byte[n]; a.Read(b,n); GC.KeepAlive(a); GC.KeepAlive(t); return b;}}
 static int Main(string[] z){
  if(z[0]=="liste"){ foreach(var f in SKFontManager.Default.GetFontFamilies()){ using var t=SKFontManager.Default.MatchFamily(f,new SKFontStyle(600,5,0)); if(t==null)continue; byte[] o; ushort w=0; if(t.TryGetTableData(0x4F532F32,out o)&&o.Length>5)w=(ushort)(o[4]<<8|o[5]); int s=0; using(var a=t.OpenStream())s=a==null?0:a.Length; Console.WriteLine($"{f} | gras Skia {t.IsBold} | OS/2 {w} | {s} o"+(t.IsBold&&w<600?"  <<< relecture":"")); } return 0; }
  bool sur=z[0]=="sur"; var p=SKFontManager.Default.MatchFamily(z[1],new SKFontStyle(600,5,0)); if(p==null){Console.WriteLine("absente");return 9;}
  var r=Sur(p); long bad=0; int N=int.Parse(z[2]);
  var th=new Thread(()=>{while(true){GC.Collect();GC.WaitForPendingFinalizers();}}){IsBackground=true};th.Start();
  for(int i=0;i<N;i++){ var b=sur?Sur(p):Actuel(p); if(!b.AsSpan().SequenceEqual(r))bad++; }
  Console.WriteLine($"{z[0]} {z[1]} ({r.Length} o) : {N} lectures, {bad} abîmées"); return bad>0?5:0;
 }}
