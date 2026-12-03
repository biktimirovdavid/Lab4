using System;
using System.Threading;

namespace Lab4;

public class ArraySorter
{
    // Общий счётчик сравнений (разделяемый ресурс)
    private long _totalComparisons;
    private readonly object _locker = new object();

    // Делегаты и события для уведомления о завершении сортировки
    public delegate void SortCompletedHandler(int[] sortedArray, long comparisons, double elapsedMilliseconds);
    public event SortCompletedHandler? BubbleSortCompleted;
    public event SortCompletedHandler? QuickSortCompleted;
    public event SortCompletedHandler? InsertionSortCompleted;
    public event SortCompletedHandler? ShellSortCompleted;

    // Событие для передачи промежуточного прогресса в окно
    public event Action<string, int>? ProgressChanged;

    // Параметры текущего запуска
    public CancellationToken Token { get; set; }
    public bool UseSharedArray { get; set; }

    // Свойство для доступа к общему счётчику
    public long TotalComparisons
    {
        get
        {
            lock (_locker)
            {
                return _totalComparisons;
            }
        }
    }

    public void ResetComparisons()
    {
        lock (_locker)
        {
            _totalComparisons = 0;
        }
    }

    private void ReportProgress(string name, long done, long total, ref int previous)
    {
        Token.ThrowIfCancellationRequested();

        int percent = (int)Math.Min(99, 100L * done / Math.Max(1L, total));

        // Отправляем событие только при изменении целого процента
        if (percent != previous)
        {
            previous = percent;
            ProgressChanged?.Invoke(name, percent);
        }
    }

    // Генерация случайного массива заданного размера
    public int[] GenerateRandomArray(int size)
    {
        Random rand = new Random();
        int[] array = new int[size];

        for (int i = 0; i < size; i++)
            array[i] = rand.Next(1000); // числа от 0 до 999

        return array;
    }

    // Копирование массива (чтобы каждый поток работал со своей копией)
    private int[] CopyArray(int[] source)
    {
        int[] copy = new int[source.Length];
        Array.Copy(source, copy, source.Length);
        return copy;
    }

    // Метод для пузырьковой сортировки (запускается в потоке)
    public void BubbleSort(int[] originalArray)
    {
        int[] array = UseSharedArray ? originalArray : CopyArray(originalArray);
        long comparisons = 0;
        int previous = -1;
        var watch = System.Diagnostics.Stopwatch.StartNew();

        for (int i = 0; i < array.Length - 1; i++)
        {
            ReportProgress("Пузырьковая", i, array.Length - 1, ref previous);

            if (UseSharedArray)
            {
                lock (array)
                {
                    BubblePass(array, i, ref comparisons);
                }
            }
            else
            {
                BubblePass(array, i, ref comparisons);
            }
        }

        watch.Stop();

        lock (_locker)
        {
            _totalComparisons += comparisons;
        }

        BubbleSortCompleted?.Invoke(array, comparisons, watch.Elapsed.TotalMilliseconds);
    }

    private static void BubblePass(int[] array, int pass, ref long comparisons)
    {
        for (int j = 0; j < array.Length - 1 - pass; j++)
        {
            comparisons++;

            if (array[j] > array[j + 1])
            {
                int temp = array[j];
                array[j] = array[j + 1];
                array[j + 1] = temp;
            }
        }
    }

    // Метод для быстрой сортировки (обёртка)
    public void QuickSort(int[] originalArray)
    {
        int[] array = UseSharedArray ? originalArray : CopyArray(originalArray);
        long comparisons = 0;
        int previous = -1;
        var watch = System.Diagnostics.Stopwatch.StartNew();

        int finished = 0;
        QuickSortRecursive(array, 0, array.Length - 1, ref comparisons, ref finished, ref previous);

        watch.Stop();

        lock (_locker)
        {
            _totalComparisons += comparisons;
        }

        QuickSortCompleted?.Invoke(array, comparisons, watch.Elapsed.TotalMilliseconds);
    }

    private void QuickSortRecursive(int[] arr, int left, int right,
        ref long comparisons, ref int finished, ref int previous)
    {
        while (left < right)
        {
            ReportProgress("Быстрая", finished, arr.Length, ref previous);

            int pivotIndex = Partition(arr, left, right, ref comparisons);
            finished++;

            // Рекурсия только для меньшей части ограничивает глубину стека
            if (pivotIndex - left < right - pivotIndex)
            {
                QuickSortRecursive(arr, left, pivotIndex - 1,
                    ref comparisons, ref finished, ref previous);

                left = pivotIndex + 1;
            }
            else
            {
                QuickSortRecursive(arr, pivotIndex + 1, right,
                    ref comparisons, ref finished, ref previous);

                right = pivotIndex - 1;
            }
        }

        if (left == right)
            finished++;
    }

    private int Partition(int[] arr, int left, int right, ref long comparisons)
    {
        if (UseSharedArray)
        {
            lock (arr)
            {
                return PartitionCore(arr, left, right, ref comparisons);
            }
        }

        return PartitionCore(arr, left, right, ref comparisons);
    }

    private static int PartitionCore(int[] arr, int left, int right, ref long comparisons)
    {
        int middle = left + (right - left) / 2;
        (arr[middle], arr[right]) = (arr[right], arr[middle]);

        int pivot = arr[right];
        int i = left - 1;

        for (int j = left; j < right; j++)
        {
            comparisons++;

            if (arr[j] < pivot)
            {
                i++;
                int temp = arr[i];
                arr[i] = arr[j];
                arr[j] = temp;
            }
        }

        int temp1 = arr[i + 1];
        arr[i + 1] = arr[right];
        arr[right] = temp1;
        return i + 1;
    }

    // Метод для сортировки вставками
    public void InsertionSort(int[] originalArray)
    {
        int[] array = UseSharedArray ? originalArray : CopyArray(originalArray);
        long comparisons = 0;
        int previous = -1;
        var watch = System.Diagnostics.Stopwatch.StartNew();

        for (int i = 1; i < array.Length; i++)
        {
            ReportProgress("Вставками", i - 1, array.Length - 1, ref previous);
            InsertStep(array, i, 1, ref comparisons);
        }

        watch.Stop();

        lock (_locker)
        {
            _totalComparisons += comparisons;
        }

        InsertionSortCompleted?.Invoke(array, comparisons, watch.Elapsed.TotalMilliseconds);
    }

    // Метод для сортировки Шелла
    public void ShellSort(int[] originalArray)
    {
        int[] array = UseSharedArray ? originalArray : CopyArray(originalArray);
        long comparisons = 0;
        int previous = -1;
        var watch = System.Diagnostics.Stopwatch.StartNew();

        // Число вставок для всех значений шага
        long done = 0;
        long total = 0;

        for (int gap = array.Length / 2; gap > 0; gap /= 2)
            total += array.Length - gap;

        // Уменьшаем шаг вдвое, пока он не дойдёт до 1
        for (int gap = array.Length / 2; gap > 0; gap /= 2)
        {
            for (int i = gap; i < array.Length; i++)
            {
                ReportProgress("Шелла", done++, total, ref previous);
                InsertStep(array, i, gap, ref comparisons);
            }
        }

        watch.Stop();

        lock (_locker)
        {
            _totalComparisons += comparisons;
        }

        ShellSortCompleted?.Invoke(array, comparisons, watch.Elapsed.TotalMilliseconds);
    }

    private void InsertStep(int[] array, int i, int gap, ref long comparisons)
    {
        if (UseSharedArray)
        {
            lock (array)
            {
                InsertValue(array, i, gap, ref comparisons);
            }
        }
        else
        {
            InsertValue(array, i, gap, ref comparisons);
        }
    }

    private static void InsertValue(int[] array, int i, int gap, ref long comparisons)
    {
        int value = array[i];
        int j = i;

        while (j >= gap)
        {
            comparisons++;

            if (array[j - gap] <= value)
                break;

            array[j] = array[j - gap];
            j -= gap;
        }

        array[j] = value;
    }
}