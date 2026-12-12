using System;

namespace Imperium.Headless;

public static class Program
{
    public static int Main(string[] args) => HeadlessRunner.Run(args, Console.Out, Console.Error);
}
