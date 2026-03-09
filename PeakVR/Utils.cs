using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx.Logging;

namespace PeakVR
{
    public class Utils
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int MessageBox(
            IntPtr hWnd,
            string text,
            string caption,
            uint type);
        
        public static void ShowNotification(string title, string content)
        {
            
        }

        public static ManualLogSource CreateLogSource(string name)
        {
            ManualLogSource logSource = new(name);
            BepInEx.Logging.Logger.Sources.Add(logSource);
            return logSource;
        }
        
        public static byte[] GetResource(string resourceName)
        {
            var asm = Assembly.GetExecutingAssembly();

            using (Stream stream = asm.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                    throw new Exception($"Resource '{resourceName}' not found!");

                // Read all bytes
                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }
        
        public static string GetResourceAsString(string resourceName)
        {
            var asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                    throw new Exception($"Resource '{resourceName}' not found!");

                using (StreamReader reader = new StreamReader(stream))
                {
                    return reader.ReadToEnd();
                }
            }
        }
    }
}