using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
namespace Lmm {
public partial class Manager {
 // .NET handles the UTF-8 flag. For unflagged legacy entries, decode per name,
 // accepting only exact byte round trips. GBK is the fallback for ambiguous Han text.
 sealed class ArchiveNames:UTF8Encoding {
  static readonly Encoding Strict=new UTF8Encoding(false,true);
  public ArchiveNames():base(false,true){}
  public override char[] GetChars(byte[] bytes,int index,int count){return GetString(bytes,index,count).ToCharArray();}
  public override int GetCharCount(byte[] bytes,int index,int count){return GetString(bytes,index,count).Length;}
  public override int GetChars(byte[] bytes,int index,int count,char[] chars,int start){
   string value=GetString(bytes,index,count);value.CopyTo(0,chars,start,value.Length);return value.Length;
  }
  public override string GetString(byte[] bytes,int index,int count){
   try{return Strict.GetString(bytes,index,count);}
   catch(DecoderFallbackException){}
   string best=null;int high=Int32.MinValue;
   foreach(int cp in new[]{936,932,949}){
    try{
     var encoding=Encoding.GetEncoding(cp,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);
     string s=encoding.GetString(bytes,index,count);
     if(!encoding.GetBytes(s).SequenceEqual(bytes.Skip(index).Take(count)))continue;
     int score=cp==936?6:0;
     foreach(char ch in s){
      if(ch>='\uac00'&&ch<='\ud7a3')score+="테스트모드스킨음성설정폴더파일한글".Contains(ch)?9:3;
      if(ch>='\u3041'&&ch<='\u30ff')score+=6;
      if(ch>='\uff61'&&ch<='\uff9f')score-=3;
      if(ch>='\ue000'&&ch<='\uf8ff')score-=8;
      if("语音战斗模组边狱皮肤技能安装汉化测试文件夹配置替换角色目录原版辛克莱贴图更新第弹包下载补丁插件".Contains(ch))score+=6;
     }
     if(score>high){best=s;high=score;}
    }catch(DecoderFallbackException){}catch(EncoderFallbackException){}
   }
   Fs.Need(best!=null,"无法安全识别 ZIP 文件名，请用 UTF-8 重新打包");
   return best;
  }
  public override string GetString(byte[] bytes){return GetString(bytes,0,bytes.Length);}
 }
 static readonly Encoding ZipNames=new ArchiveNames();
 // Only stream regular file bytes. No archive entry chooses an output path for tar.
 static void Tar(string archive,string args,Action<Stream> consume){
  var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"tar.exe");
  Fs.Need(File.Exists(exe),"当前 Windows 缺少 tar.exe，请改用 ZIP");
  var si=new ProcessStartInfo(exe,args.Replace("@FILE@", "\""+archive+"\"")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(exe)};
  using(var proc=Process.Start(si)){
   proc.ErrorDataReceived+=delegate{};proc.BeginErrorReadLine();
   using(var timeout=new Timer(_=>{try{if(!proc.HasExited)proc.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}},null,120000,Timeout.Infinite)){
    try{
     consume(proc.StandardOutput.BaseStream);
     proc.WaitForExit();Fs.Need(proc.ExitCode==0,"归档损坏、已加密或系统 tar 不支持此格式");
    }finally{if(!proc.HasExited)proc.Kill();}
   }
  }
 }
 static string[] Listing(string input,string option){
  using(var memory=new MemoryStream()){
   Tar(input,option+" @FILE@",s=>{
    var buf=new byte[16384];int n;
    while((n=s.Read(buf,0,buf.Length))>0){Fs.Need(memory.Length+n<=4194304,"归档清单超限");memory.Write(buf,0,n);}
   });
   // Windows bsdtar inherits the ANSI locale, including localized month names in -tvf.
   // Only the leading file-type byte of verbose output is interpreted.
   var codec=option=="-tvf"?Encoding.ASCII:Encoding.GetEncoding(Encoding.Default.CodePage,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);
   return codec.GetString(memory.ToArray()).Replace("\r\n","\n").TrimEnd('\n').Split('\n');
  }
 }
 static void ExtractTar(string input,string temp){
  using(var locked=File.Open(input,FileMode.Open,FileAccess.Read,FileShare.Read)){
   var names=Listing(input,"-tf");var meta=Listing(input,"-tvf");
   Fs.Need(names.Length==meta.Length&&names.Length<=6000,"归档项目数超限或文件名无效");
   var allowed=new Dictionary<string,string>(Fs.Eq);
   for(int i=0;i<names.Length;i++){
    string raw=names[i];var s=raw;
    while(s.StartsWith("./"))s=s.Substring(2);
    if(s==""&&meta[i].StartsWith("d"))continue;
    string rel=Fs.Rel(s.TrimEnd('/'));
    Fs.Need(raw.IndexOf('\\')<0&&!raw.StartsWith("-"),"归档含特殊文件名，请用 ZIP");
    if(meta[i].StartsWith("d"))continue;
    Fs.Need(meta[i].StartsWith("-")&&!allowed.ContainsKey(rel),"归档中有链接、重复文件或特殊设备");
    allowed.Add(rel,raw);
   }
   long total=0;
   foreach(var item in allowed){
    var path=Fs.At(temp,item.Key);Directory.CreateDirectory(Fs.Io(Path.GetDirectoryName(path)));
    using(var output=File.Open(Fs.Io(path),FileMode.CreateNew,FileAccess.Write)){
     // bsdtar treats entry names as globs, including after --.
     string literal=item.Value.Replace("[",@"\[").Replace("]",@"\]");
     Tar(input,"-xOf @FILE@ -- \""+literal+"\"",s=>{
      long size=0;var buf=new byte[65536];int n;
      while((n=s.Read(buf,0,buf.Length))>0){size+=n;total+=n;Fs.Need(size<=1073741824&&total<=2147483648L,"解压体积超限");output.Write(buf,0,n);}
     });
    }
   }
  }
 }
}
}
