using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace Hauto.ViewModel
{
    public class BaseViewModel : ThreadController, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            var handler = PropertyChanged;
            if (handler == null)
            {
                return;
            }

            void Raise() => handler(this, new PropertyChangedEventArgs(propertyName));

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                Raise();
                return;
            }

            dispatcher.BeginInvoke((Action)Raise);
        }
    }

    public class ThreadController
    {
        public delegate void ThreadAction();
        public delegate Task AsyncThreadAction();

        [Newtonsoft.Json.JsonIgnore]
        public Task? _Task;
        [Newtonsoft.Json.JsonIgnore]
        private CancellationTokenSource? _tokenSource;
        [Newtonsoft.Json.JsonIgnore]
        private PauseTokenSource? _pauseSource;

        public bool StopTask()
        {
            if (_Task == null || _tokenSource == null)
            {
                return true;
            }

            try
            {
                if (!_tokenSource.IsCancellationRequested)
                {
                    _tokenSource.Cancel();
                }
                return true;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
            catch (Exception ex)
            {
                Hauto.Core.AppLogger.LogError("StopTask error", ex);
                return false;
            }
        }

        public async Task<bool> StopTaskAsync(int timeoutMs = 2000)
        {
            if (_Task == null || _tokenSource == null)
            {
                return true;
            }

            try
            {
                if (!_tokenSource.IsCancellationRequested)
                {
                    _tokenSource.Cancel();
                }
                var finished = await Task.WhenAny(_Task, Task.Delay(timeoutMs));
                return finished == _Task;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
            catch (Exception ex)
            {
                Hauto.Core.AppLogger.LogError("StopTaskAsync error", ex);
                return false;
            }
        }

        public void TaskWait(CancellationTokenSource tokenSource, PauseTokenSource pauseSource)
        {
            _ = StartTask(async () =>
            {
                while (!tokenSource.IsCancellationRequested)
                {
                    await pauseSource.Token.PauseIfRequestedAsync(tokenSource.Token);
                    await Task.Delay(TimeSpan.FromSeconds(1), tokenSource.Token);
                }
            }, tokenSource, pauseSource);
        }

        public bool StartTask(ThreadAction action, CancellationTokenSource? tokenSource, PauseTokenSource? pauseSource)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            return StartTaskCore(() =>
            {
                action();
                return Task.CompletedTask;
            }, tokenSource, pauseSource);
        }

        public bool StartTask(AsyncThreadAction action, CancellationTokenSource? tokenSource, PauseTokenSource? pauseSource)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            return StartTaskCore(action, tokenSource, pauseSource);
        }

        private bool StartTaskCore(AsyncThreadAction action, CancellationTokenSource? tokenSource, PauseTokenSource? pauseSource)
        {
            if (_Task != null && !_Task.IsCompleted)
            {
                try
                {
                    _tokenSource?.Cancel();
                    _Task.Wait(500);
                }
                catch { }
                _Task = null;
            }

            try
            {
                _tokenSource = tokenSource;
                _pauseSource = pauseSource;
                _Task = tokenSource == null
                    ? Task.Run(() => action())
                    : Task.Run(() => action(), tokenSource.Token);

                return true;
            }
            catch
            {
                return false;
            }
        }

        public async Task<bool> PauseTask()
        {
            if (_Task == null || _pauseSource == null)
            {
                return true;
            }

            try
            {
                await _pauseSource.PauseAsync();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public async Task<bool> ResumeTask()
        {
            if (_Task == null || _pauseSource == null)
            {
                return true;
            }

            try
            {
                await _pauseSource.ResumeAsync();
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public class PauseTokenSource
    {
        private bool _paused;
        private bool _pauseRequested;

        private TaskCompletionSource<bool>? _resumeRequestTcs;
        private TaskCompletionSource<bool>? _pauseConfirmationTcs;

        private readonly SemaphoreSlim _stateAsyncLock = new(1, 1);
        private readonly SemaphoreSlim _pauseRequestAsyncLock = new(1, 1);

        public PauseToken Token => new(this);

        public async Task<bool> IsPaused(CancellationToken token = default)
        {
            await _stateAsyncLock.WaitAsync(token);
            try
            {
                return _paused;
            }
            finally
            {
                _stateAsyncLock.Release();
            }
        }

        public async Task ResumeAsync(CancellationToken token = default)
        {
            await _stateAsyncLock.WaitAsync(token);
            try
            {
                if (!_paused)
                {
                    return;
                }

                await _pauseRequestAsyncLock.WaitAsync(token);
                try
                {
                    var resumeRequestTcs = _resumeRequestTcs;
                    _paused = false;
                    _pauseRequested = false;
                    _resumeRequestTcs = null;
                    _pauseConfirmationTcs = null;
                    resumeRequestTcs?.TrySetResult(true);
                }
                finally
                {
                    _pauseRequestAsyncLock.Release();
                }
            }
            finally
            {
                _stateAsyncLock.Release();
            }
        }

        public async Task PauseAsync(CancellationToken token = default)
        {
            await _stateAsyncLock.WaitAsync(token);
            try
            {
                if (_paused)
                {
                    return;
                }

                Task? pauseConfirmationTask = null;

                await _pauseRequestAsyncLock.WaitAsync(token);
                try
                {
                    _pauseRequested = true;
                    _resumeRequestTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _pauseConfirmationTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    pauseConfirmationTask = WaitForPauseConfirmationAsync(token);
                }
                finally
                {
                    _pauseRequestAsyncLock.Release();
                }

                if (pauseConfirmationTask != null)
                {
                    await pauseConfirmationTask;
                }

                _paused = true;
            }
            finally
            {
                _stateAsyncLock.Release();
            }
        }

        private async Task WaitForResumeRequestAsync(CancellationToken token)
        {
            var resumeRequestTcs = _resumeRequestTcs ?? throw new InvalidOperationException("Pause has not been requested.");

            using (token.Register(() => resumeRequestTcs.TrySetCanceled(token), useSynchronizationContext: false))
            {
                await resumeRequestTcs.Task;
            }
        }

        private async Task WaitForPauseConfirmationAsync(CancellationToken token)
        {
            var pauseConfirmationTcs = _pauseConfirmationTcs ?? throw new InvalidOperationException("Pause confirmation is not available.");

            using (token.Register(() => pauseConfirmationTcs.TrySetCanceled(token), useSynchronizationContext: false))
            {
                await pauseConfirmationTcs.Task;
            }
        }

        internal async Task PauseIfRequestedAsync(CancellationToken token = default)
        {
            Task? resumeRequestTask = null;

            await _pauseRequestAsyncLock.WaitAsync(token);
            try
            {
                if (!_pauseRequested)
                {
                    return;
                }

                resumeRequestTask = WaitForResumeRequestAsync(token);
                _pauseConfirmationTcs?.TrySetResult(true);
            }
            finally
            {
                _pauseRequestAsyncLock.Release();
            }

            if (resumeRequestTask != null)
            {
                await resumeRequestTask;
            }
        }
    }

    public readonly struct PauseToken
    {
        private readonly PauseTokenSource _source;

        public PauseToken(PauseTokenSource source)
        {
            _source = source;
        }

        public Task<bool> IsPaused()
        {
            return _source.IsPaused();
        }

        public Task PauseIfRequestedAsync(CancellationToken token = default)
        {
            return _source.PauseIfRequestedAsync(token);
        }
    }

    class RelayCommand<T> : ICommand
    {
        private readonly Predicate<T>? _canExecute;
        private readonly Action<T> _execute;

        public RelayCommand(Predicate<T>? canExecute, Action<T> execute)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        public bool CanExecute(object? parameter)
        {
            return _canExecute == null ? true : _canExecute(ConvertParameter(parameter));
        }

        public void Execute(object? parameter)
        {
            _execute(ConvertParameter(parameter));
        }

        public event EventHandler? CanExecuteChanged
        {
            add { CommandManager.RequerySuggested += value; }
            remove { CommandManager.RequerySuggested -= value; }
        }

        private static T ConvertParameter(object? parameter)
        {
            if (parameter is T value)
            {
                return value;
            }

            return default!;
        }
    }
}
