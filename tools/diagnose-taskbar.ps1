param([string]$CapturePath,[switch]$VerifyTransparency,[string]$ApplicationPath)
$ErrorActionPreference='Stop'
$drawingAssembly=if($PSVersionTable.PSEdition -eq 'Core'){@([System.Drawing.Bitmap].Assembly.Location)+(Get-ChildItem -LiteralPath $PSHOME -Filter 'System.Private.Windows.*.dll' | ForEach-Object FullName)}else{@('System.Drawing')}
Add-Type @'
using System;using System.Collections.Generic;using System.Runtime.InteropServices;
public class StatsRenderProbe {
[StructLayout(LayoutKind.Sequential)]public struct Rect{public int L,T,R,B;}
public delegate bool Callback(IntPtr window,IntPtr data);
[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string c,string n);
[DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr p,Callback c,IntPtr d);
[DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr w,out Rect r);
[DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr w,out uint p);
[DllImport("user32.dll")]public static extern bool SetProcessDpiAwarenessContext(IntPtr p);
[DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr w);
[DllImport("user32.dll")]static extern int ReleaseDC(IntPtr w,IntPtr d);
[DllImport("gdi32.dll")]static extern uint GetPixel(IntPtr d,int x,int y);
[DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr d);
[DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleBitmap(IntPtr d,int w,int h);
[DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr d,IntPtr o);
[DllImport("gdi32.dll")]static extern bool BitBlt(IntPtr d,int x,int y,int w,int h,IntPtr source,int sx,int sy,uint op);
[DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr o);
[DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr d);
[DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]public static extern IntPtr GetWindowLongPtr(IntPtr w,int i);
[DllImport("user32.dll",EntryPoint="SetWindowLongPtrW",SetLastError=true)]public static extern IntPtr SetWindowLongPtr(IntPtr w,int i,IntPtr v);
[DllImport("user32.dll",SetLastError=true)]public static extern bool SetLayeredWindowAttributes(IntPtr w,uint key,byte a,uint f);
[DllImport("user32.dll")]public static extern bool RedrawWindow(IntPtr w,IntPtr r,IntPtr region,uint f);
[DllImport("user32.dll")]static extern bool ShowWindow(IntPtr w,int command);
[DllImport("dwmapi.dll")]static extern int DwmFlush();
public static IntPtr Find(uint process){IntPtr root=FindWindow("Shell_TrayWnd",null),result=IntPtr.Zero;EnumChildWindows(root,delegate(IntPtr w,IntPtr d){uint p;GetWindowThreadProcessId(w,out p);if(p==process)result=w;return true;},IntPtr.Zero);return result;}
static uint[] BackgroundRow(IntPtr window){
 Rect r;GetWindowRect(window,out r);IntPtr screen=GetDC(IntPtr.Zero),dc=CreateCompatibleDC(screen),bitmap=CreateCompatibleBitmap(screen,r.R-r.L,1),old=SelectObject(dc,bitmap);var pixels=new uint[(r.R-r.L+2)/9];int index=0;
 try{if(!BitBlt(dc,0,0,r.R-r.L,1,screen,r.L,r.T+2,0x40CC0020))throw new Exception("Screen copy failed");for(int x=3;x<r.R-r.L-3;x+=9)pixels[index++]=GetPixel(dc,x,0);}
 finally{SelectObject(dc,old);DeleteObject(bitmap);DeleteDC(dc);ReleaseDC(IntPtr.Zero,screen);}return pixels;
}
public static string CompareBackground(IntPtr window){
 var visible=BackgroundRow(window);uint[] backing;ShowWindow(window,0);
 try{DwmFlush();backing=BackgroundRow(window);}finally{ShowWindow(window,4);DwmFlush();}
 int largest=0,total=0,n=0;for(int i=0;i<visible.Length;i++)for(int shift=0;shift<=16;shift+=8){int delta=Math.Abs((int)((visible[i]>>shift)&255)-(int)((backing[i]>>shift)&255));largest=Math.Max(largest,delta);total+=delta;n++;}
 return "{\"samples\":"+visible.Length+",\"largestChannelDifference\":"+largest+",\"meanChannelDifference\":"+((double)total/n).ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+"}";
}
public static string Sample(IntPtr window,string capturePath){
 Rect r;if(!GetWindowRect(window,out r)||r.R<=r.L||r.B<=r.T)throw new Exception("Owned window has no valid bounds");
 IntPtr screen=GetDC(IntPtr.Zero),dc=CreateCompatibleDC(screen),bitmap=CreateCompatibleBitmap(screen,r.R-r.L,r.B-r.T),old=SelectObject(dc,bitmap);int blue=0,light=0,valid=0;
 try{
  // Copy the composed screen once; GetPixel on the desktop DC per sample is very slow.
  // CAPTUREBLT includes layered windows. Only our taskbar strip's rectangle is copied.
  if(!BitBlt(dc,0,0,r.R-r.L,r.B-r.T,screen,r.L,r.T,0x40CC0020))throw new Exception("Screen copy failed");
  for(int y=2;y<r.B-r.T-2;y+=3)for(int x=2;x<r.R-r.L-2;x+=3){uint c=GetPixel(dc,x,y);if(c==0xffffffff)continue;valid++;int red=(int)(c&255),green=(int)((c>>8)&255),b=(int)((c>>16)&255);if(red<80&&green>70&&green<200&&b>210)blue++;if(Math.Abs(red-245)<3&&Math.Abs(green-245)<3&&Math.Abs(b-245)<3)light++;}
  if(!String.IsNullOrEmpty(capturePath))using(var image=System.Drawing.Image.FromHbitmap(bitmap))image.Save(capturePath,System.Drawing.Imaging.ImageFormat.Png);
 }finally{SelectObject(dc,old);DeleteObject(bitmap);DeleteDC(dc);ReleaseDC(IntPtr.Zero,screen);}
 return "{\"bluePixels\":"+blue+",\"surfacePixels\":"+light+",\"validPixels\":"+valid+"}";
}
}
'@ -ReferencedAssemblies $drawingAssembly
[StatsRenderProbe]::SetProcessDpiAwarenessContext([IntPtr]::new(-4))|Out-Null
if(-not $ApplicationPath){$ApplicationPath=Join-Path $PSScriptRoot '..\bin\StatsWindows.exe'}
$statsExecutable=[IO.Path]::GetFullPath($ApplicationPath)
$statsApp=Get-Process -Name StatsWindows | Where-Object { $_.Path -eq $statsExecutable }
if(@($statsApp).Count -ne 1){throw 'Expected exactly one running Stats application'}
$statsWindow=[StatsRenderProbe]::Find([uint32]$statsApp.Id)
if($statsWindow -eq [IntPtr]::Zero){throw 'Owned Stats taskbar child not found'}
$statsBounds=New-Object StatsRenderProbe+Rect
[StatsRenderProbe]::GetWindowRect($statsWindow,[ref]$statsBounds)|Out-Null
$statsStyle=[StatsRenderProbe]::GetWindowLongPtr($statsWindow,-20).ToInt64()
[pscustomobject]@{Window=$statsWindow.ToInt64();Rect=$statsBounds;ExtendedStyle=$statsStyle;Before=([StatsRenderProbe]::Sample($statsWindow,$CapturePath)|ConvertFrom-Json)}|ConvertTo-Json -Depth 4
if($VerifyTransparency){[pscustomobject]@{BackgroundComparison=([StatsRenderProbe]::CompareBackground($statsWindow)|ConvertFrom-Json)}|ConvertTo-Json -Depth 3}
