// Read-only check of what the AMD driver offers on this machine.
using OmniKami.Windows;

Console.OutputEncoding = System.Text.Encoding.UTF8;
using var amd = Adlx.TryOpen(out var problem);
if (amd is null) { Console.WriteLine(problem); return 1; }
Console.WriteLine($"Gráfica: {amd.GpuName}");
var s = amd.Read();
Console.WriteLine($"Límite de FPS: {s.Cap}  rango {(s.Cap is null ? "-" : amd.CapRange())}");
Console.WriteLine($"RSR:  {s.Rsr}\nRIS:  {s.Ris}\nAFMF: {s.Afmf}");
foreach (var p in amd.Problems) Console.WriteLine($"Aviso: {p}");
return 0;
