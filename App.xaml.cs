using System;
using System.Threading;
using System.Windows;

namespace Friend
{
    public partial class App : Application
    {
        private Mutex _singleInstanceMutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool isFirstInstance;
            _singleInstanceMutex = new Mutex(
                true,
                @"Local\FriendAvatar.SingleInstance",
                out isFirstInstance);

            if (!isFirstInstance)
            {
                Shutdown();
                return;
            }

            MainWindow window = new MainWindow();
            MainWindow = window;
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_singleInstanceMutex != null)
            {
                try
                {
                    _singleInstanceMutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                    // This instance may not own the mutex if another copy was already running.
                }

                _singleInstanceMutex.Dispose();
            }

            base.OnExit(e);
        }
    }
}
