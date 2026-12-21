// LocalTicks contributions by Codex, 2026-12-15/21. See LICENSE and NOTICE.md.
// LocalTicks, Codex, 2026-12-15. Optional compatibility with an unmodified local server.
// No code or data from the companion is linked into this application.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Http;
using Microsoft.Win32.SafeHandles;
using Elements.Battle;

namespace PCRCalculatorServer;

internal sealed class OriginalService : IDisposable
{
    private static readonly string Program = SelectCompanion();
    private static string SelectCompanion()
    {
        var updated = Path.Combine(AppContext.BaseDirectory, "PCRCalculatorServer.upstream.exe");
        return File.Exists(updated) ? updated : Path.Combine(AppContext.BaseDirectory, "PCRCalculatorServer.original.exe");
    }
    private readonly SemaphoreSlim gate = new(1);
    private static readonly Lazy<bool> CompanionPresent=new(() => OperatingSystem.IsWindows() && File.Exists(Program));
    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect=false })
        { Timeout = TimeSpan.FromMinutes(15) };
    private SafeFileHandle job;
    private Process child;
    private Uri endpoint;
    private bool disposed;
    private readonly Timer idleTimer;
    private int forwards;
    private long lastUse;
    private const int IdleMs = 90000;
    public OriginalService()
    {
        idleTimer=new Timer(CloseWhenIdle,null,Timeout.Infinite,Timeout.Infinite);
    }

    private void CloseWhenIdle(object unused)
    {
        gate.Wait();
        try
        {
            if (disposed || forwards!=0 || child==null) return;
            var left=IdleMs-(Environment.TickCount64-lastUse);
            if (left>0) { idleTimer.Change((int)left,Timeout.Infinite); return; }
            CloseChild();
            Console.WriteLine("[LocalTicks] Released idle original server.");
        }
        catch (Exception e) { Console.Error.WriteLine("[LocalTicks] Idle close: "+e.Message); }
        finally { gate.Release(); }
    }

    internal static bool Available =>
#if DONT_USE_EX
        CompanionPresent.Value;
#else
        false;
#endif

    internal static bool Standard(BattleSimulationRequest q)
    {
        if (q == null || !q.IsGuildBattle || q.IsTalentQuest || !q.IsSkipping ||
            q.GuildEnemyList == null || q.GuildEnemyList.Count==0 || q.WaveGroupId != 0 ||
            q.LabyrinthDifficulty!=0 || q.LabyrinthQuestId!=0 ||
            q.LabyrinthEnhancedNodeIds?.Count>0 || q.LabyrinthRelicIds?.Count>0 ||
            q.LabyrinthOwnedUnitIds?.Count>0 || q.LabyrinthOwnedUnitsCount>0 ||
            q.LabyrinthOwnedUnitRoleCounts?.Count>0 || q.LabyrinthOwnedUnitTalentCounts?.Count>0 ||
            q.LabyrinthAlphaRupee!=0) return false;
        foreach (int id in q.GuildEnemyList)
            if (id/100000000!=4) return false;
        return true;
    }

    private void CloseChild()
    {
        job?.Dispose();
        job=null;
        var old=child;
        child=null;
        endpoint=null;
        if (old==null) return;
        try
        {
            if (!old.HasExited && !old.WaitForExit(250)) old.Kill();
        }
        catch (InvalidOperationException) {}
        finally { old.Dispose(); }
    }

    private async Task<Uri> GetEndpoint(bool debug)
    {
        await gate.WaitAsync();
        try
        {
            if (disposed) throw new ObjectDisposedException(nameof(OriginalService));
            if (endpoint!=null && child!=null && !child.HasExited)
            {
                forwards++;
                return endpoint;
            }
            CloseChild();
            int port;
            using (var listener = new TcpListener(IPAddress.Loopback,0))
            {
                listener.Start();
                port=((IPEndPoint)listener.LocalEndpoint).Port;
            }
            var info=new ProcessStartInfo(Program)
            {
                UseShellExecute=false,
                WorkingDirectory=Directory.GetCurrentDirectory(),
                CreateNoWindow=true,
                WindowStyle=ProcessWindowStyle.Hidden
            };
            foreach (var arg in new[]{"--server","--host","127.0.0.1","--port",port.ToString()})
                info.ArgumentList.Add(arg);
            if (debug) info.ArgumentList.Add("--debug");
            // Adopt the exact database selection that the primary server already loaded.
            var version=PCRCaculator.MainManager.Instance.Version;
            var pinned=Newtonsoft.Json.Linq.JObject.FromObject(version);
            pinned["useLatestProd"]=false;
            info.Environment["PCRCALC_VERSION_DATA"]=pinned.ToString(Newtonsoft.Json.Formatting.None);
            job=OwnedJob.Create();
            child=Process.Start(info) ?? throw new IOException("Cannot start original server.");
            if (!OwnedJob.AssignProcessToJobObject(job,child.SafeHandle))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            var uri=new Uri($"http://127.0.0.1:{port}/simulate");
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            while (!child.HasExited)
            {
                try
                {
                    using var body=new StringContent("[]",System.Text.Encoding.UTF8,"application/json");
                    using var ready=await http.PostAsync(uri,body,deadline.Token);
                    if (ready.IsSuccessStatusCode && await ready.Content.ReadAsStringAsync(deadline.Token)=="[]" && !child.HasExited)
                    {
                        Console.WriteLine($"[LocalTicks] Original server ready, local PID {child.Id}.");
                        forwards++;
                        return endpoint=uri;
                    }
                }
                catch (HttpRequestException) {}
                await Task.Delay(150,deadline.Token);
            }
            throw new IOException("The original server exited during startup.");
        }
        catch
        {
            CloseChild();
            throw;
        }
        finally { gate.Release(); }
    }

    // The entire batch goes through one engine, including mixed-mode requests.
    // Replay the original UTF-8 payload, without serializing defaulted model fields.
    internal async Task Forward(HttpContext context, bool debug)
    {
        bool acquired=false;
        try
        {
            var target=await GetEndpoint(debug);
            acquired=true;
            context.Request.Body.Position=0;
            using var body=new StreamContent(context.Request.Body);
            body.Headers.ContentType=System.Net.Http.Headers.MediaTypeHeaderValue.Parse(context.Request.ContentType ?? "application/json");
            using var message=new HttpRequestMessage(HttpMethod.Post,target) {Content=body};
            using var response=await http.SendAsync(message,HttpCompletionOption.ResponseHeadersRead,context.RequestAborted);
            context.Response.StatusCode=(int)response.StatusCode;
            context.Response.ContentType=response.Content.Headers.ContentType?.ToString() ?? "application/json";
            context.Response.Headers["X-MZQ-Engine"]="original";
            await response.Content.CopyToAsync(context.Response.Body,context.RequestAborted);
        }
        catch (Exception e) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
        {
            Console.Error.WriteLine("[LocalTicks] Original server: "+e.Message);
            context.Response.StatusCode=503;
            await context.Response.WriteAsJsonAsync(new {message="原版服务未就绪，请使用原版启动脚本。"});
        }
        finally
        {
            if (acquired)
            {
                await gate.WaitAsync();
                try
                {
                    if (--forwards==0 && !disposed)
                    {
                        lastUse=Environment.TickCount64;
                        idleTimer.Change(IdleMs,Timeout.Infinite);
                    }
                }
                finally { gate.Release(); }
            }
        }
    }

    public void Dispose()
    {
        gate.Wait();
        try { disposed=true; idleTimer.Dispose(); CloseChild(); http.Dispose(); }
        finally { gate.Release(); }
    }

    // Ensure tools that forcibly close their own server also close its child.
    private static class OwnedJob
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct BasicLimits
        {
            internal long PerProcessTime, PerJobTime;
            internal uint Flags;
            internal UIntPtr Minimum, Maximum;
            internal uint ActiveProcesses;
            internal UIntPtr Affinity;
            internal uint Priority, Scheduling;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct ExtendedLimits
        {
            internal BasicLimits Basic;
            internal ulong ReadCount, WriteCount, OtherCount, ReadBytes, WriteBytes, OtherBytes;
            internal UIntPtr ProcessLimit, JobLimit, PeakProcess, PeakJob;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        private static extern SafeFileHandle CreateJobObject(IntPtr attrs,string name);
        [DllImport("kernel32.dll",SetLastError=true)]
        private static extern bool SetInformationJobObject(SafeFileHandle job,int kind,ref ExtendedLimits data,uint size);
        [DllImport("kernel32.dll",SetLastError=true)]
        internal static extern bool AssignProcessToJobObject(SafeFileHandle job,SafeProcessHandle process);
        internal static SafeFileHandle Create()
        {
            var h=CreateJobObject(IntPtr.Zero,null);
            var limits=new ExtendedLimits();
            limits.Basic.Flags=0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if(!h.IsInvalid && SetInformationJobObject(h,9,ref limits,(uint)Marshal.SizeOf<ExtendedLimits>())) return h;
            int code=Marshal.GetLastWin32Error();
            h.Dispose();
            throw new System.ComponentModel.Win32Exception(code);
        }
    }
}
