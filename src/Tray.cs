using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CodexDigits
{
    internal sealed class Tray : NativeWindow, IDisposable
    {
        public static readonly Guid Identity = new Guid("85ea04b0-d2cb-4a75-a6ac-d35da9a999ef");
        const int IconMessage = 0x8001;
        const int MouseMenu = 0x007b;
        readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        private bool added;
        private bool themeChanged;
        internal int? Published { get { return added ? value : null; } }
        private bool remaining;
        private string tip;
        private int? value;
        private Color color;
        private int size;
        internal Action RefreshRequested, QuitRequested;
        internal Action<bool> ModeChanged;

        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Data {
            public uint cbSize;
            public IntPtr hWnd;
            public uint id, flags, callback;
            public IntPtr icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string tooltip;
            public uint state, stateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=256)] public string info;
            public uint version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=64)] public string infoTitle;
            public uint infoFlags;
            public Guid guid;
            public IntPtr balloonIcon;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct IconId {
            public uint cbSize;
            public IntPtr hWnd;
            public uint id;
            public Guid guid;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Box { public int left, top, right, bottom; }

        [DllImport("shell32.dll", CharSet=CharSet.Unicode, EntryPoint="Shell_NotifyIconW",ExactSpelling=true)]
        static extern bool Notify(uint action, ref Data data);
        [DllImport("shell32.dll", ExactSpelling=true)]
        static extern int Shell_NotifyIconGetRect(ref IconId id, out Box box);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool AppendMenu(IntPtr menu,uint flags,UIntPtr id,string name);
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr owner,IntPtr param);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg, IntPtr w, IntPtr l);

        internal static Rectangle Bounds()
        {
            var id = new IconId { cbSize=(uint)Marshal.SizeOf(typeof(IconId)), guid=Identity };
            Box b;
            return Shell_NotifyIconGetRect(ref id, out b) < 0 ? Rectangle.Empty :
                Rectangle.FromLTRB(b.left, b.top, b.right, b.bottom);
        }

        internal Tray()
        {
            CreateHandle(new CreateParams { Caption="Codex 숫자 모니터", ExStyle=0x80 });
        }

        Data BaseData()
        {
            return new Data { cbSize=(uint)Marshal.SizeOf(typeof(Data)), hWnd=Handle,
                id=1, flags=0x20, guid=Identity };
        }

        internal void ShowNumber(int? number, int used, bool showLeft, string tooltip)
        {
            remaining=showLeft;
            int px=Digits.PixelSize;
            if (added && !themeChanged && tip==tooltip && number==value && size==px) return;
            themeChanged=false;
            Color next=Digits.Ink(Digits.LightTheme(),used);
            bool redraw = !added || number != value || next != color || size != px;
            Data d=BaseData();
            d.flags |= 1 | 4 | 0x80; // callbacks, default tooltip, including version 4
            d.callback=IconMessage;
            d.tooltip=tooltip;
            if (redraw) {
                d.flags |= 2;
                using (var bmp=Digits.Render(px,number,next)) d.icon=bmp.GetHicon();
            }
            try {
                if (!added) {
                    added=Notify(0,ref d);
                    if (!added) added=Notify(1,ref d);
                    if (added) {
                        Data ver=BaseData();
                        ver.version=4;
                        Notify(4,ref ver);
                    }
                } else if (!Notify(1,ref d)) {
                    // Explorer can go away while the program is still running.
                    added=false;
                }
                tip=tooltip;
                color=next;
                value=number;
                size=px;
            } finally {
                if (d.icon!=IntPtr.Zero) Digits.DestroyIcon(d.icon);
            }
        }

        void Menu()
        {
            var menu=CreatePopupMenu();
            if (menu==IntPtr.Zero) return;
            int command;
            try {
                AppendMenu(menu,remaining ? 0u : 8u,(UIntPtr)1,"사용률 표시");
                AppendMenu(menu,remaining ? 8u : 0u,(UIntPtr)2,"남은 비율 표시");
                AppendMenu(menu,0x800,UIntPtr.Zero,null);
                AppendMenu(menu,0,(UIntPtr)3,"지금 새로 고침");
                AppendMenu(menu,0,(UIntPtr)4,"종료");
                SetForegroundWindow(Handle);
                var box=Bounds();
                var pt=box.IsEmpty ? Cursor.Position : new Point(box.Left+box.Width/2,box.Top);
                command=TrackPopupMenuEx(menu,0x100 | 0x02 | 0x20 | 0x04,pt.X,pt.Y,Handle,IntPtr.Zero);
                PostMessage(Handle,0,IntPtr.Zero,IntPtr.Zero);
            } finally { DestroyMenu(menu); }
            if (command==1 || command==2) ModeChanged(command==2);
            if (command==3) RefreshRequested();
            if (command==4) QuitRequested();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == IconMessage) {
                int evt = (int)(m.LParam.ToInt64() & 0xffff);
                if (evt==MouseMenu || evt==0x205) Menu();
                else if (evt==0x400 || evt==0x401 || evt==0x202) RefreshRequested();
                return;
            }
            if (taskbarCreated!=0 && m.Msg==taskbarCreated) {added=false;return;}
            if (m.Msg==0x1a || m.Msg==0x31a || m.Msg==0x2e0 || m.Msg==0x7e) themeChanged=true;
            if (m.Msg==0x10 && QuitRequested!=null) {QuitRequested();return;}
            if (m.Msg==0x11) {m.Result=new IntPtr(1);return;}
            if (m.Msg==0x16 && m.WParam!=IntPtr.Zero && QuitRequested!=null) {QuitRequested();return;}
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle==IntPtr.Zero) return;
            Data d=BaseData();
            Notify(2,ref d);
            DestroyHandle();
        }
    }
}
