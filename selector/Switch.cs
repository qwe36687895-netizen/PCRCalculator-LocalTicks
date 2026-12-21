// LocalTicks contributions by Codex, 2026-12-15/21. See LICENSE and NOTICE.md.
// LocalTicks MZQ server selector, Codex 2026-12-15. Does not touch any player saves.
using System;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

internal static class Selector
{
    const string Original="B4CA23E90244F7264D69F41AD7F682A6CACFBD04A0F4E986B796C910F83D695F";
    const string Fast="BUILD_HASH";
    static string Hash(string file)
    {
        using(var h=SHA256.Create())
        using(var f=File.OpenRead(file))
            return BitConverter.ToString(h.ComputeHash(f)).Replace("-","");
    }
    static void EnsureFile(string path)
    {
        if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("文件缺失或是链接，已停止切换。"+path);
    }
    static void CheckIdle(string dir)
    {
        foreach(var name in new[]{"PCRCalculatorServer","PCRCalculatorServer.original","PCRCalculatorServer.blue","PCRCalculatorServer.tick","PCRCalculatorServer.upstream"})
        {
            foreach(var p in Process.GetProcessesByName(name))
            {
                using(p)
                {
                    string exe;
                    try {exe=p.MainModule.FileName;}
                    catch(InvalidOperationException){continue;}
                    if(String.Equals(Path.GetDirectoryName(exe),dir,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("请先关闭正在运行的 MZQ 服务端或自动改轴任务，再切换。程序没有强行结束进程。");
                }
            }
        }
    }
    static int Run(string mode)
    {
        string here=AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var local=new DirectoryInfo(here);
        if(local.Name!="LocalTicks" || local.Parent==null || local.Parent.Name!="server")
            throw new InvalidOperationException("请把工具保留在 MZQ 的 server\\LocalTicks 目录。");
        var dir=local.Parent.FullName;
        if(((local.Attributes|local.Parent.Attributes)&FileAttributes.ReparsePoint)!=0)throw new IOException("不支持目录链接。");
        var current=Path.Combine(dir,"PCRCalculatorServer.exe");
        var original=Path.Combine(dir,"PCRCalculatorServer.original.exe");
        var fast=Path.Combine(dir,"PCRCalculatorServer.tick.exe");
        EnsureFile(current);
        var active=Hash(current);
        if(active!=Original && active!=Fast)throw new IOException("当前服务端已经变化，可能已更新版本。未覆盖任何文件。");
        if(mode=="status")
        {
            Console.WriteLine(active==Fast ? "当前为会战加速版 LocalTicks 2（上游 a626800d）。" : "当前为官方 2.11.1。");
            return 0;
        }
        if(mode!="enable" && mode!="restore")throw new ArgumentException("Usage: Switch.exe enable | restore | status");
        bool enable=mode=="enable";
        string incoming=enable?fast:original;
        string outgoing=enable?original:fast;
        string desired=enable?Fast:Original;
        if(active==desired){ Console.WriteLine("已是所选版本，无需切换。");return 0;}
        CheckIdle(dir);
        EnsureFile(incoming);
        if(File.Exists(outgoing)||Directory.Exists(outgoing)||Hash(incoming)!=desired)
            throw new IOException("文件校验不符或目标名已占用。未覆盖任何文件。");
        File.Replace(incoming,current,outgoing,false);
        if(Hash(current)!=desired || Hash(outgoing)!=active)
            throw new IOException("切换后校验未通过，请使用独立备份。");
        Console.WriteLine(enable ? "已启用会战加速版。原版保留在同一目录。" : "已还原官方 2.11.1。加速版保留在同一目录。");
        Console.WriteLine("下次启动服务端生效。客户端、轴表和游戏配置没有变化。");
        return 0;
    }
    public static int Main(string[] args)
    {
        try
        {
            bool owned=false;
            using(var m=new Mutex(false,@"Local\PCRCalculatorServerLocalTicksSelector"))
            {
                try
                {
                    try{owned=m.WaitOne(0);}catch(AbandonedMutexException){owned=true;}
                    if(!owned)throw new IOException("已有切换操作正在运行。");
                    return Run(args.Length==1 ? args[0] : "status");
                }
                finally{if(owned)m.ReleaseMutex();}
            }
        }
        catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
    }
}
