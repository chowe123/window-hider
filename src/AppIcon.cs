using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace WindowHider
{
    public static class AppIcon
    {
        private const string ResourceName = "WindowHider.app.ico";

        public static Icon Get(Size size)
        {
            Stream stream = typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName);
            if (stream == null) return SystemIcons.Application;
            using (stream)
            {
                try
                {
                    return new Icon(stream, size);
                }
                catch (ArgumentException)
                {
                    return SystemIcons.Application;
                }
            }
        }

        public static Icon GetSmall()
        {
            return Get(SystemInformation.SmallIconSize);
        }

        public static Icon GetLarge()
        {
            return Get(new Size(48, 48));
        }
    }
}
