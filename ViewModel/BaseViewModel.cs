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

        private long _runId = 0;
        public long CurrentRunId => Volatile.Read(ref _runId);

        [Newtonsoft.Json.JsonIgnore]
        public Task? _Task;
        [Newtonsoft.Json.JsonIgnore]
        private CancellationTokenSource? _tokenSource;
        [Newtonsoft.Json.JsonIgnore]
        private PauseTokenSource? _pauseSource;
        [Newtonsoft.Json.JsonIgnore]
        private CancellationTokenSource? _pendingTokenSource;
        [Newtonsoft.Json.JsonIgnore]
        private volatile bool _stopRequested;

        public bool StopTask()
        {
            _stopRequested = true;
            _pauseSource?.CancelPendingPause();
            try
            {
                _pendingTokenSource?.Cancel();
            }
            catch { }

            if (_Task == null && _tokenSource == null)
            {
                return true;
            }

            try
            {
                if (_tokenSource != null && !_tokenSource.IsCancellationRequested)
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
            _stopRequested = true;
            _pauseSource?.CancelPendingPause();
            try
            {
                _pendingTokenSource?.Cancel();
            }
            catch { }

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

        public async Task<bool> StartTaskAsync(AsyncThreadAction action, CancellationTokenSource? tokenSource, PauseTokenSource? pauseSource, int timeoutMs = 3000)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            _stopRequested = false;
            _pendingTokenSource = tokenSource;

            if (_Task != null && !_Task.IsCompleted)
            {
                try
                {
                    _tokenSource?.Cancel();
                    _pauseSource?.CancelPendingPause();
                    var completedTask = await Task.WhenAny(_Task, Task.Delay(timeoutMs));
                    if (completedTask != _Task || !_Task.IsCompleted)
                    {
                        Hauto.Core.AppLogger.LogWarn($"StartTaskAsync: previous task {_Task.Id} did not complete within {timeoutMs}ms.");
                        _pendingTokenSource = null;
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    Hauto.Core.AppLogger.LogError("StartTaskAsync wait error", ex);
                    _pendingTokenSource = null;
                    return false;
                }
                _Task = null;
            }

            if (_stopRequested || (tokenSource != null && tokenSource.IsCancellationRequested))
            {
                Hauto.Core.AppLogger.LogInfo("StartTaskAsync: Stop requested while waiting for previous task. Aborting new task startup.");
                _pendingTokenSource = null;
                return false;
            }

            try
            {
                Interlocked.Increment(ref _runId);
                _tokenSource = tokenSource;
                _pauseSource = pauseSource;
                _pendingTokenSource = null;
                _Task = tokenSource == null
                    ? Task.Run(() => action())
                    : Task.Run(() => action(), tokenSource.Token);

                return true;
            }
            catch
            {
                _pendingTokenSource = null;
                return false;
            }
        }

        private bool StartTaskCore(AsyncThreadAction action, CancellationTokenSource? tokenSource, PauseTokenSource? pauseSource)
        {
            _stopRequested = false;
            _pendingTokenSource = tokenSource;

            if (_Task != null && !_Task.IsCompleted)
            {
                try
                {
                    _tokenSource?.Cancel();
                    _pauseSource?.CancelPendingPause();

                    // If called on the UI Dispatcher thread, avoid blocking the message pump for 3s
                    var dispatcher = Application.Current?.Dispatcher;
                    int waitTimeoutMs = (dispatcher != null && dispatcher.CheckAccess()) ? 100 : 3000;

                    if (!_Task.Wait(waitTimeoutMs))
                    {
                        Hauto.Core.AppLogger.LogWarn($"StartTaskCore: previous task {_Task.Id} is still running after cancellation wait ({waitTimeoutMs}ms).");
                        _pendingTokenSource = null;
                        return false;
                    }
                }
                catch (AggregateException) { }
                catch (Exception ex)
                {
                    Hauto.Core.AppLogger.LogError("Error waiting for previous task to cancel", ex);
                    _pendingTokenSource = null;
                    return false;
                }
                _Task = null;
            }

            if (_stopRequested || (tokenSource != null && tokenSource.IsCancellationRequested))
            {
                _pendingTokenSource = null;
                return false;
            }

            try
            {
                Interlocked.Increment(ref _runId);
                _tokenSource = tokenSource;
                _pauseSource = pauseSource;
                _pendingTokenSource = null;
                _Task = tokenSource == null
                    ? Task.Run(() => action())
                    : Task.Run(() => action(), tokenSource.Token);

                return true;
            }
            catch
            {
                _pendingTokenSource = null;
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

        public void CancelPendingPause()
        {
            try
            {
                _pauseRequested = false;
                _paused = false;
                _pauseConfirmationTcs?.TrySetCanceled();
                _resumeRequestTcs?.TrySetResult(true);
            }
            catch { }
        }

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

                try
                {
                    if (pauseConfirmationTask != null)
                    {
                        await pauseConfirmationTask;
                    }

                    _paused = true;
                }
                catch (OperationCanceledException)
                {
                    await _pauseRequestAsyncLock.WaitAsync(CancellationToken.None);
                    try
                    {
                        _pauseRequested = false;
                        _resumeRequestTcs?.TrySetCanceled();
                        _pauseConfirmationTcs?.TrySetCanceled();
                        _resumeRequestTcs = null;
                        _pauseConfirmationTcs = null;
                    }
                    finally
                    {
                        _pauseRequestAsyncLock.Release();
                    }
                    throw;
                }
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
