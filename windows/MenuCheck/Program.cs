using System;

namespace MenuCheck
{
    internal static class Program
    {
        /// <summary>WPF draws only on a single-threaded apartment.</summary>
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length == 3 && args[0] == "pictures") return Drawings.Run(args[1], args[2]);
                if (args.Length == 3 && args[0] == "live") return Live.Run(args[1], args[2]);
            }
            catch (Exception failure)
            {
                Console.Error.WriteLine(failure);
                return 2;
            }
            Console.Error.WriteLine("usage: MenuCheck pictures <folder> <docs/images> | MenuCheck live <Tysha.exe> <folder>");
            return 64;
        }
    }
}
