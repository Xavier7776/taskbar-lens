using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using StatsWindows;

internal static class ThermalIpcTests {
    [STAThread]
    public static int Main(string[] args){
        if(args.Length==3&&args[0]=="helper")return ThermalReader.RunHelper(args[1],args[2],e=>Console.Error.WriteLine(e));
        Process child=null;
        try {
            string name="StatsWindows.Thermal."+Guid.NewGuid().ToString("N");
            var security=new PipeSecurity();security.SetAccessRuleProtection(true,false);security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
            string payload;
            using(var pipe=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096,security)){
                var connection=pipe.BeginWaitForConnection(null,null);
                child=Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,"helper "+name+" "+Process.GetCurrentProcess().Id){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardError=true});
                ThermalReader.FinishConnection(pipe,connection,child.Handle,()=>false);
                if(!pipe.IsConnected)throw new Exception("Connection was lost after EndWaitForConnection");
                using(var writer=new StreamWriter(pipe,new UTF8Encoding(false),1024,true){AutoFlush=true})using(var reader=new StreamReader(pipe,Encoding.UTF8,false,1024,true)){
                    writer.WriteLine("sample");
                    var reply=Task.Run(()=>ThermalReader.ReadBoundedLine(reader,2048));
                    if(!reply.Wait(10000))throw new Exception("Actual helper response timed out");
                    payload=reply.Result;string[] fields=(payload??"").Split('|');double cpu,gpu;
                    if(fields.Length!=3||!Double.TryParse(fields[0],NumberStyles.Float,CultureInfo.InvariantCulture,out cpu)||!Double.TryParse(fields[1],NumberStyles.Float,CultureInfo.InvariantCulture,out gpu))throw new Exception("Invalid sensor protocol reply: "+payload);
                }
            }
            if(!child.WaitForExit(5000))throw new Exception("Helper did not exit when the parent pipe closed");
            if(child.ExitCode!=0)throw new Exception("Helper returned "+child.ExitCode+": "+child.StandardError.ReadToEnd());
            string encoded=payload.Replace("\\","\\\\").Replace("\"","\\\"").Replace("\r","\\r").Replace("\n","\\n");
            Console.WriteLine("{\"passed\":true,\"helperExitCode\":0,\"actualPayload\":\""+encoded+"\",\"checks\":[\"async connection lifetime\",\"production helper PID/path validation\",\"request/response\",\"helper exit after disconnect\"]}");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally{if(child!=null){if(!child.HasExited)child.Kill();child.Dispose();}}
    }
}
