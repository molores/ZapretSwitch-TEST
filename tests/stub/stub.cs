using System; using System.IO; using System.Threading;
static class P { static int Main(string[] a) { // stand-in for winws2.exe in window tests
  string dir = AppDomain.CurrentDomain.BaseDirectory;
  File.AppendAllText(Path.Combine(dir, "stub.log"), a.Length + " args\n");
  if (File.Exists(Path.Combine(dir, "stub-fail"))) { Console.WriteLine("windivert: error opening filter: access denied"); return 1; }
  Thread.Sleep(Timeout.Infinite); return 0; } }
