using System;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Windows.Threading;

// MacShell's lock screen as the first thing after Windows starts. For PCs where Windows signs in by itself: otherwise its own page has just asked for the password.
// A task starts MacShell at the sign-in, seconds before Windows gets to the Startup folder; Black.cs is the first to run. The entry there stays, in case the task is missing.
// shortcut: the task knows this folder by name; switch it off and on again after moving MacShell
static class AtStart
{
    const string Name = "MacShell at sign-in";

    // starts the rest once Windows' desktop is there, but not later than after half a minute
    public static void Then(Func<bool> ready, Action go) { var end = DateTime.UtcNow.AddSeconds(30); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) }; t.Tick += (s, e) => { if (!ready() && DateTime.UtcNow < end) return; t.Stop(); go(); }; t.Start(); }

    static dynamic Root() { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); return s.GetFolder("\\"); }
    public static void Switch(bool on)
    {
        Opt.Set("lock at start", on); if (!on) { try { Root().DeleteTask(Name, 0); } catch (FileNotFoundException) { } return; }
        string me = WindowsIdentity.GetCurrent().User.Value; Shell.AutoStart = true;
        Root().RegisterTask(Name, "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Triggers><LogonTrigger><UserId>" + me + "</UserId></LogonTrigger></Triggers><Principals><Principal id=\"me\"><UserId>" + me + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
            "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>2</Priority></Settings>" + // no time limit: else it is ended after three days. 2: before the other start-up programs, the highest that works without admin
            "<Actions Context=\"me\"><Exec><Command>" + SecurityElement.Escape(System.Reflection.Assembly.GetExecutingAssembly().Location) + "</Command><Arguments>--login</Arguments></Exec></Actions></Task>", 6, null, null, 3, null);
    }
}
