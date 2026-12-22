using System; using System.IO; using System.Threading;
static class P { static int Main(string[] a) { // stand-in for winws2.exe in window tests
  string dir = AppDomain.CurrentDomain.BaseDirectory;
  File.AppendAllText(Path.Combine(dir, "stub.log"), string.Join(" ", a) + "\n");
  if (File.Exists(Path.Combine(dir, "stub-fail"))) { Console.WriteLine("windivert: error opening filter: access denied"); return 1; }
  string noload = Path.Combine(dir, "stub-noload"); // fail once the way Windows does when it cannot load the program
  if (File.Exists(noload)) { File.Delete(noload); return unchecked((int)0xC0000142); }
  Thread.Sleep(Timeout.Infinite); return 0; } }
