using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Threading;

namespace Lab4
{
    public partial class MainViewModel : ObservableObject
    {
        private readonly ArraySorter _sorter;
        private readonly SynchronizationContext _uiContext;
        private int[]? _originalArray;

        private int[]? _workingArray;
        private readonly Stopwatch _watch = new Stopwatch();
        private SemaphoreSlim? _semaphore;

        // Сортировки, которые запущены или ожидают разрешения семафора
        private readonly HashSet<Action<int[]>> _busy = new();

        private CancellationTokenSource? _cancelSource;

        // Наблюдаемые свойства
        [ObservableProperty]
        private int _arraySize = 1000;

        [ObservableProperty]
        private string _originalArrayString = "";

        [ObservableProperty]
        private string _bubbleSortResult = "";

        [ObservableProperty]
        private string _quickSortResult = "";

        [ObservableProperty]
        private string _insertionSortResult = "";

        [ObservableProperty]
        private string _shellSortResult = "";

        [ObservableProperty]
        private string _totalComparisons = "Общее число сравнений: 0";

        [ObservableProperty]
        private bool _canGenerate = true;

        public int[] ThreadChoices { get; } = { 1, 2, 3, 4 };

        [ObservableProperty]
        private int _threadCount = 4;

        [ObservableProperty]
        private bool _useSharedArray;

        [ObservableProperty]
        private string _totalTime = "";

        [ObservableProperty]
        private int _bubbleProgress;

        [ObservableProperty]
        private int _quickProgress;

        [ObservableProperty]
        private int _insertionProgress;

        [ObservableProperty]
        private int _shellProgress;

        public MainViewModel()
        {
            _sorter = new ArraySorter();
            _uiContext = SynchronizationContext.Current
                ?? new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher);

            // Подписка на события завершения сортировки
            _sorter.BubbleSortCompleted += OnBubbleSortCompleted;
            _sorter.QuickSortCompleted += OnQuickSortCompleted;
            _sorter.InsertionSortCompleted += OnInsertionSortCompleted;
            _sorter.ShellSortCompleted += OnShellSortCompleted;

            // Подписка на событие промежуточного прогресса
            _sorter.ProgressChanged += OnProgressChanged;
        }

        // Команда генерации массива
        [RelayCommand(CanExecute = nameof(CanGenerateArray))]
        private void GenerateArray()
        {
            _originalArray = _sorter.GenerateRandomArray(ArraySize);

            // Отображаем первые 30 элементов
            OriginalArrayString = "Исходный массив: " +
                string.Join(", ", _originalArray.Take(20)) +
                (ArraySize > 20 ? "..." : "");

            ResetResults();
            RefreshCommands();
        }

        private void ResetResults()
        {
            // Сбрасываем предыдущие результаты
            BubbleSortResult = QuickSortResult = InsertionSortResult = ShellSortResult = "";
            BubbleProgress = QuickProgress = InsertionProgress = ShellProgress = 0;

            _sorter.ResetComparisons();
            UpdateTotalComparisons();
            TotalTime = "";
        }

        private bool CanGenerateArray() => CanGenerate && ArraySize > 0;

        partial void OnArraySizeChanged(int value)
        {
            GenerateArrayCommand.NotifyCanExecuteChanged();
        }

        private bool CanSort(Action<int[]> sort) =>
            _originalArray != null &&
            !_busy.Contains(sort) &&
            _cancelSource?.IsCancellationRequested != true;

        // Пузырьковая сортировка
        private bool CanSortBubble() => CanSort(_sorter.BubbleSort);

        [RelayCommand(CanExecute = nameof(CanSortBubble))]
        private void BubbleSort()
        {
            BubbleProgress = 0;
            StartSort(_sorter.BubbleSort, text => BubbleSortResult = text);
        }

        // Быстрая сортировка
        private bool CanSortQuick() => CanSort(_sorter.QuickSort);

        [RelayCommand(CanExecute = nameof(CanSortQuick))]
        private void QuickSort()
        {
            QuickProgress = 0;
            StartSort(_sorter.QuickSort, text => QuickSortResult = text);
        }

        // Сортировка вставками
        private bool CanSortInsertion() => CanSort(_sorter.InsertionSort);

        [RelayCommand(CanExecute = nameof(CanSortInsertion))]
        private void InsertionSort()
        {
            InsertionProgress = 0;
            StartSort(_sorter.InsertionSort, text => InsertionSortResult = text);
        }

        // Сортировка Шелла
        private bool CanSortShell() => CanSort(_sorter.ShellSort);

        [RelayCommand(CanExecute = nameof(CanSortShell))]
        private void ShellSort()
        {
            ShellProgress = 0;
            StartSort(_sorter.ShellSort, text => ShellSortResult = text);
        }

        // Запуск четырёх сортировок для сравнения общего времени
        private bool CanRunAll() => CanGenerate && _originalArray != null;

        [RelayCommand(CanExecute = nameof(CanRunAll))]
        private void RunAll()
        {
            ResetResults();

            BubbleSort();
            QuickSort();
            InsertionSort();
            ShellSort();
        }

        private void StartSort(Action<int[]> sort, Action<string> status)
        {
            if (_cancelSource == null)
            {
                CanGenerate = false;
                _cancelSource = new CancellationTokenSource();
                _semaphore = new SemaphoreSlim(ThreadCount, ThreadCount);

                _sorter.Token = _cancelSource.Token;
                _sorter.UseSharedArray = UseSharedArray;
                _watch.Restart();

                // В общем режиме создаём один рабочий массив на весь запуск.
                // Исходный массив сохраняем, чтобы можно было повторить опыт.
                _workingArray = UseSharedArray
                    ? (int[])_originalArray!.Clone()
                    : _originalArray!;

                TotalTime = "Идёт измерение...";
            }

            _busy.Add(sort);
            status("Ожидает свободный поток...");
            RefreshCommands();

            int[] array = _workingArray!;
            CancellationToken token = _cancelSource.Token;
            SemaphoreSlim semaphore = _semaphore!;

            Thread thread = new Thread(() =>
            {
                bool entered = false;

                try
                {
                    // Ожидаем разрешение. Ожидание можно отменить.
                    semaphore.Wait(token);
                    entered = true;

                    token.ThrowIfCancellationRequested();
                    _uiContext.Post(_ => status("Сортируется..."), null);
                    sort(array);
                }
                catch (OperationCanceledException)
                {
                    string message = entered ? "Прервано" : "Отменено до запуска";
                    _uiContext.Post(_ => status(message), null);
                }
                catch (Exception ex)
                {
                    string message = ex.Message;
                    _uiContext.Post(_ => status("Ошибка: " + message), null);
                }
                finally
                {
                    // Возвращаем разрешение только после успешного Wait.
                    if (entered)
                        semaphore.Release();

                    _uiContext.Post(_ => FinishThread(sort), null);
                }
            });

            thread.IsBackground = true;
            thread.Start();
        }

        private void FinishThread(Action<int[]> sort)
        {
            _busy.Remove(sort);

            if (_busy.Count == 0)
            {
                _watch.Stop();
                TotalTime = $"Общее время: {_watch.Elapsed.TotalMilliseconds:F2} мс";

                // Все работники закончили: теперь можно показать общий итог.
                if (_sorter.UseSharedArray && !_cancelSource!.IsCancellationRequested)
                    TotalTime += " | Общий массив: " + FormatArray(_workingArray!);

                _semaphore!.Dispose();
                _semaphore = null;
                _cancelSource!.Dispose();
                _cancelSource = null;
                _workingArray = null;
                CanGenerate = true;
            }

            RefreshCommands();
        }

        // Команда прерывания всех сортировок
        private bool CanCancel() => _cancelSource is { IsCancellationRequested: false };

        [RelayCommand(CanExecute = nameof(CanCancel))]
        private void CancelAll()
        {
            _cancelSource!.Cancel();
            RefreshCommands();
        }

        private void RefreshCommands()
        {
            // Обновляем состояние команд сортировок
            GenerateArrayCommand.NotifyCanExecuteChanged();
            BubbleSortCommand.NotifyCanExecuteChanged();
            QuickSortCommand.NotifyCanExecuteChanged();
            InsertionSortCommand.NotifyCanExecuteChanged();
            ShellSortCommand.NotifyCanExecuteChanged();
            RunAllCommand.NotifyCanExecuteChanged();
            CancelAllCommand.NotifyCanExecuteChanged();
        }

        // Обновление прогресса из фонового потока
        private void OnProgressChanged(string name, int percent)
        {
            _uiContext.Post(_ =>
            {
                switch (name)
                {
                    case "Пузырьковая":
                        BubbleProgress = percent;
                        break;

                    case "Быстрая":
                        QuickProgress = percent;
                        break;

                    case "Вставками":
                        InsertionProgress = percent;
                        break;

                    case "Шелла":
                        ShellProgress = percent;
                        break;
                }
            }, null);
        }

        // Обработчики событий (вызываются из фоновых потоков)
        private void OnBubbleSortCompleted(int[] sortedArray, long comparisons, double elapsedMs)
        {
            string preview = FormatArray(sortedArray);

            _uiContext.Post(_ =>
            {
                BubbleProgress = 100;
                BubbleSortResult = $"Пузырьковая: {preview}, время: {elapsedMs:F2} мс, сравнений: {comparisons}";
                UpdateTotalComparisons();
                BubbleSortCommand.NotifyCanExecuteChanged();
            }, null);
        }

        private void OnQuickSortCompleted(int[] sortedArray, long comparisons, double elapsedMs)
        {
            string preview = FormatArray(sortedArray);

            _uiContext.Post(_ =>
            {
                QuickProgress = 100;
                QuickSortResult = $"Быстрая: {preview}, время: {elapsedMs:F2} мс, сравнений: {comparisons}";
                UpdateTotalComparisons();
                QuickSortCommand.NotifyCanExecuteChanged();
            }, null);
        }

        private void OnInsertionSortCompleted(int[] sortedArray, long comparisons, double elapsedMs)
        {
            string preview = FormatArray(sortedArray);

            _uiContext.Post(_ =>
            {
                InsertionProgress = 100;
                InsertionSortResult = $"Вставками: {preview}, время: {elapsedMs:F2} мс, сравнений: {comparisons}";
                UpdateTotalComparisons();
                InsertionSortCommand.NotifyCanExecuteChanged();
            }, null);
        }

        private void OnShellSortCompleted(int[] sortedArray, long comparisons, double elapsedMs)
        {
            string preview = FormatArray(sortedArray);

            _uiContext.Post(_ =>
            {
                ShellProgress = 100;
                ShellSortResult = $"Шелла: {preview}, время: {elapsedMs:F2} мс, сравнений: {comparisons}";
                UpdateTotalComparisons();
                ShellSortCommand.NotifyCanExecuteChanged();
            }, null);
        }

        private void UpdateTotalComparisons()
        {
            TotalComparisons = $"Общее число сравнений: {_sorter.TotalComparisons}";
        }

        private string FormatArray(int[] arr)
        {
            lock (arr)
            {
                if (arr.Length <= 20)
                    return string.Join(", ", arr);
                else
                    return string.Join(", ", arr.Take(20)) + "...";
            }
        }
    }
}