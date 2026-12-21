using Xunit;

// UI-тесты создают окно MainWindow, а InitializeComponent грузит BAML в общий
// Application.Current.Resources. Два класса тестов, запущенные параллельно,
// гонятся за этим ресурсом: отсюда «Collection was modified» и гонка в
// System.IO.Packaging.PackagePart (известный дефект WPF при параллельной
// загрузке ресурсов). UI-тесты должны идти строго последовательно.
[assembly: CollectionBehavior(DisableTestParallelization = true)]