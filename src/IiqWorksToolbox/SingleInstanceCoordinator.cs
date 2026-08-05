using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class SingleInstanceCoordinator : IDisposable
    {
        private const string DefaultInstanceKey =
            "KIDCadillac.iiQWorksSimToolbox.V2";
        private const int ShowWindowNormal = 5;
        private const int ShowWindowRestore = 9;

        private readonly Mutex ownershipMutex;
        private readonly EventWaitHandle activationEvent;
        private readonly ManualResetEvent shutdownEvent;
        private readonly string windowPropertyName;
        private Thread listenerThread;
        private Action activationCallback;
        private Form attachedForm;
        private bool ownsMutex;
        private bool disposed;

        private delegate bool EnumWindowsCallback(
            IntPtr window,
            IntPtr parameter);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(
            EnumWindowsCallback callback,
            IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetProp(
            IntPtr window,
            string name);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProp(
            IntPtr window,
            string name,
            IntPtr value);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr RemoveProp(
            IntPtr window,
            string name);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(
            IntPtr window,
            out uint processId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindowAsync(
            IntPtr window,
            int command);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BringWindowToTop(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(uint processId);

        private SingleInstanceCoordinator(string instanceKey)
        {
            var token = BuildToken(instanceKey);
            windowPropertyName =
                "KIDCadillac.IiqWorksToolbox.V2.Window." + token;
            activationEvent = new EventWaitHandle(
                false,
                EventResetMode.AutoReset,
                @"Local\KIDCadillac.IiqWorksToolbox.V2.Activate." + token);
            shutdownEvent = new ManualResetEvent(false);
            bool createdNew;
            ownershipMutex = new Mutex(
                true,
                @"Local\KIDCadillac.IiqWorksToolbox.V2.Mutex." + token,
                out createdNew);
            IsPrimary = createdNew;
            ownsMutex = createdNew;
        }

        internal bool IsPrimary { get; private set; }

        internal static SingleInstanceCoordinator Acquire()
        {
            return new SingleInstanceCoordinator(DefaultInstanceKey);
        }

        internal static SingleInstanceCoordinator AcquireForProbe(
            string probeKey)
        {
            return new SingleInstanceCoordinator(
                DefaultInstanceKey + ".Probe." + (probeKey ?? string.Empty));
        }

        internal void Attach(Form form)
        {
            if (!IsPrimary)
            {
                throw new InvalidOperationException(
                    "Only the primary instance can attach a window.");
            }
            if (form == null)
            {
                throw new ArgumentNullException("form");
            }
            if (attachedForm != null)
            {
                throw new InvalidOperationException(
                    "The primary window is already attached.");
            }

            attachedForm = form;
            attachedForm.HandleCreated += AttachedFormHandleCreated;
            attachedForm.HandleDestroyed += AttachedFormHandleDestroyed;
            if (attachedForm.IsHandleCreated)
            {
                RegisterAttachedWindow();
            }
            StartListening(ActivateAttachedForm);
        }

        internal void StartListening(Action callback)
        {
            if (!IsPrimary)
            {
                throw new InvalidOperationException(
                    "Only the primary instance can listen for activation.");
            }
            if (callback == null)
            {
                throw new ArgumentNullException("callback");
            }
            if (listenerThread != null)
            {
                throw new InvalidOperationException(
                    "The activation listener is already running.");
            }

            activationCallback = callback;
            listenerThread = new Thread(ListenForActivation)
            {
                IsBackground = true,
                Name = "iiQWorks Toolbox activation listener",
            };
            listenerThread.Start();
        }

        internal bool RedirectToPrimary()
        {
            if (IsPrimary || disposed)
            {
                return false;
            }

            IntPtr window;
            uint processId;
            var foundWindow = TryFindPrimaryWindow(
                out window,
                out processId);
            if (foundWindow && processId != 0)
            {
                AllowSetForegroundWindow(processId);
            }

            var signaled = false;
            try
            {
                signaled = activationEvent.Set();
            }
            catch (ObjectDisposedException)
            {
            }

            var activated = foundWindow && ActivateWindow(window);
            return signaled || activated;
        }

        private void ListenForActivation()
        {
            var handles = new WaitHandle[]
            {
                activationEvent,
                shutdownEvent,
            };
            while (true)
            {
                var index = WaitHandle.WaitAny(handles);
                if (index != 0)
                {
                    return;
                }
                var callback = activationCallback;
                if (callback == null)
                {
                    continue;
                }
                try
                {
                    callback();
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
            }
        }

        private void ActivateAttachedForm()
        {
            var form = attachedForm;
            if (form == null || form.IsDisposed || form.Disposing)
            {
                return;
            }
            try
            {
                form.BeginInvoke(new Action(delegate
                {
                    if (form.IsDisposed || form.Disposing)
                    {
                        return;
                    }
                    if (!form.Visible)
                    {
                        form.Show();
                    }
                    ActivateWindow(form.Handle);
                    form.BringToFront();
                    form.Activate();
                }));
            }
            catch (InvalidOperationException)
            {
            }
        }

        private bool TryFindPrimaryWindow(
            out IntPtr window,
            out uint processId)
        {
            var foundWindow = IntPtr.Zero;
            uint foundProcessId = 0;
            var currentProcessId = (uint)Process.GetCurrentProcess().Id;
            EnumWindows(delegate(IntPtr candidate, IntPtr parameter)
            {
                if (GetProp(candidate, windowPropertyName) == IntPtr.Zero)
                {
                    return true;
                }
                uint candidateProcessId;
                GetWindowThreadProcessId(candidate, out candidateProcessId);
                if (candidateProcessId == 0 ||
                    candidateProcessId == currentProcessId)
                {
                    return true;
                }
                foundWindow = candidate;
                foundProcessId = candidateProcessId;
                return false;
            }, IntPtr.Zero);
            window = foundWindow;
            processId = foundProcessId;
            return foundWindow != IntPtr.Zero;
        }

        private static bool ActivateWindow(IntPtr window)
        {
            if (window == IntPtr.Zero)
            {
                return false;
            }
            if (IsIconic(window))
            {
                ShowWindowAsync(window, ShowWindowRestore);
            }
            else if (!IsWindowVisible(window))
            {
                ShowWindowAsync(window, ShowWindowNormal);
            }
            var raised = BringWindowToTop(window);
            return SetForegroundWindow(window) || raised;
        }

        private void AttachedFormHandleCreated(object sender, EventArgs e)
        {
            RegisterAttachedWindow();
        }

        private void AttachedFormHandleDestroyed(object sender, EventArgs e)
        {
            UnregisterAttachedWindow();
        }

        private void RegisterAttachedWindow()
        {
            var form = attachedForm;
            if (form != null && form.IsHandleCreated)
            {
                SetProp(
                    form.Handle,
                    windowPropertyName,
                    new IntPtr(1));
            }
        }

        private void UnregisterAttachedWindow()
        {
            var form = attachedForm;
            if (form != null && form.IsHandleCreated)
            {
                RemoveProp(form.Handle, windowPropertyName);
            }
        }

        private static string BuildToken(string instanceKey)
        {
            using (var sha256 = SHA256.Create())
            {
                var hash = sha256.ComputeHash(
                    Encoding.UTF8.GetBytes(instanceKey ?? string.Empty));
                return BitConverter.ToString(hash, 0, 12)
                    .Replace("-", string.Empty);
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }
            disposed = true;
            shutdownEvent.Set();
            if (listenerThread != null &&
                listenerThread != Thread.CurrentThread)
            {
                listenerThread.Join(2000);
            }

            if (attachedForm != null)
            {
                UnregisterAttachedWindow();
                attachedForm.HandleCreated -= AttachedFormHandleCreated;
                attachedForm.HandleDestroyed -= AttachedFormHandleDestroyed;
                attachedForm = null;
            }
            activationCallback = null;

            activationEvent.Dispose();
            shutdownEvent.Dispose();
            if (ownsMutex)
            {
                try
                {
                    ownershipMutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                }
                ownsMutex = false;
            }
            ownershipMutex.Dispose();
        }
    }
}
