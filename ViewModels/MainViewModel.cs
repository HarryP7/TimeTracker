using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TimeTracker.Data.Interfaces;
using TimeTracker.Models;
using TimeTracker.Services;

namespace TimeTracker.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    // Репозитории
    private readonly ITaskRepository _taskRepository;
    private readonly ISubTaskRepository _subTaskRepository;
    private readonly IGeneralInfoTimeDayRepository _generalInfoTimeDayRepository;
    private readonly IAppSettingsRepository _appSettingsRepository;

    // Сервисы
    private readonly IDayLogService _dayLogService;
    private readonly TaskManagementService _taskManagementService;
    private readonly TimeCalculationService _timeCalcService;

    /// <summary>
    /// Проигрыватель звуковых сигналов (mp3). Не блокирует UI/глобальный таймер.
    /// </summary>
    private MediaPlayer? _mediaPlayer;

    /// <summary>
    /// Таймер отложенного сигнала («Отложить на 5 минут»)
    /// </summary>
    private DispatcherTimer? _snoozeTimer;

    /// <summary>
    /// Тип последнего сигнала для корректного повтора при откладывании
    /// </summary>
    private string _pendingAlertType = string.Empty;

    /// <summary>
    /// Глобальные настройки (пути к мелодиям)
    /// </summary>
    private AppSettings _appSettings = new();

    /// <summary>
    /// Путь к мелодии «Обед» по умолчанию (в выходной папке приложения)
    /// </summary>
    private static readonly string DefaultLunchSoundPath =
        Path.Combine(AppContext.BaseDirectory, "media", "music", "lunch.mp3");

    /// <summary>
    /// Путь к мелодии «Завершение работы» по умолчанию (в выходной папке приложения)
    /// </summary>
    private static readonly string DefaultEndWorkSoundPath =
        Path.Combine(AppContext.BaseDirectory, "media", "music", "endWorkingDay.mp3");

    /// <summary>
    /// Глобальный таймер учета времени работы
    /// </summary>
    private DispatcherTimer? _globalTimer;

    /// <summary>
    /// Активная задача по которой запущен таймер
    /// </summary>
    private SubTaskLog? _activeSubTask;

    /// <summary>
    /// Время начала паузы
    /// </summary>
    private DateTime? _pauseStartedAt;

    /// <summary>
    /// Флаг: сигнал «Обед» (4 часа) уже был показан за текущий день
    /// </summary>
    private bool _lunchAlertShown;

    /// <summary>
    /// Флаг: сигнал «Завершение работы» (8 часов) уже был показан за текущий день
    /// </summary>
    private bool _endAlertShown;

    private bool _isSettingsMenuOpen;
    private bool _isSettingPopupOpen;
    private string _selectedEditField = string.Empty;
    private string _settingEditTitle = string.Empty;

    /// <summary>
    /// Токен отмены
    /// </summary>
    private CancellationTokenSource _cts = new();

    private string _newTaskName = string.Empty;
    private DateTime _selectedDate = DateTime.Today;
    
    /// <summary>
    /// Формат общего затраченного времени работы
    /// </summary>
    private string _totalTimeFormatted = "00:00:00";

    /// <summary>
    /// Сумма секунд «Всего за день» — то же значение, из которого формируется TotalTimeFormatted.
    /// Используется для расчёта порогов сигналов (обед/завершение), чтобы сигнал не опережал экран.
    /// </summary>
    private int _totalWorkSeconds;

    /// <summary>
    /// Формат времени начала работы
    /// </summary>
    private string _startTimeFormatted = "--:--:--";
    
    /// <summary>
    /// Формат общего времени пауз
    /// </summary>
    private string _totalPauseFormatted = "00:00:00";
    
    /// <summary>
    /// Формат прогнозного времени завершения работы
    /// </summary>
    private string _estimatedEndTimeFormatted = "--:--:--";

    /// <summary>
    /// Формат фактического времени завершения работы
    /// </summary>
    private string _workEndTimeFormatted = "--:--:--";

    /// <summary>
    /// Формат баланса времени (затраченное время - 8 часов)
    /// </summary>
    private string _timeBalanceFormatted = "--:--:--";

    /// <summary>
    /// Флаг: рабочий день завершен (Время завершения != null)
    /// </summary>
    private bool _isWorkCompleted;
    
    /// <summary>
    /// Флаг: был ли обед
    /// </summary>
    private bool _isLunchIncluded = false;

    // Свойства для модального изменения времени
    private string _adjustHours = "0";
    private string _adjustMinutes = "0";
    private string _adjustSeconds = "0";
    
    /// <summary>
    /// Флаг: Добавление или вычитание времени в подзадачах
    /// </summary>
    private bool _isAdjustPositive = true;

    /// <summary>
    /// Текущее инфо по общему времени
    /// </summary>
    private GeneralInfoTimeDay? _currentDayInfo;

    public ObservableCollection<TaskModel> Tasks { get; } = new();

    public string NewTaskName { get => _newTaskName; set { _newTaskName = value; OnPropertyChanged(); } }
    public DateTime SelectedDate { get => _selectedDate; set { _selectedDate = value; OnPropertyChanged(); CancelAndReload(); } }
    
    /// <summary>
    /// История названий подзадач для автодополнения
    /// </summary>
    //public ObservableCollection<string> HistorySubTaskNames { get => _historySubTaskNames; set { _historySubTaskNames = value; OnPropertyChanged(); } }
    public string TotalTimeFormatted { get => _totalTimeFormatted; set { _totalTimeFormatted = value; OnPropertyChanged(); } }

    /// <summary>
    /// Отображение времени начала
    /// </summary>
    public string StartTimeFormatted { get => _startTimeFormatted; set { _startTimeFormatted = value; OnPropertyChanged(); } }
    
    /// <summary>
    /// Отображение общего времени пауз
    /// </summary>
    public string TotalPauseFormatted { get => _totalPauseFormatted; set { _totalPauseFormatted = value; OnPropertyChanged(); } }
    
    /// <summary>
    /// Отображение прогнозного времени завершения работы
    /// </summary>
    public string EstimatedEndTimeFormatted { get => _estimatedEndTimeFormatted; set { _estimatedEndTimeFormatted = value; OnPropertyChanged(); } }

    /// <summary>
    /// Отображение фактического времени завершения работы
    /// </summary>
    public string WorkEndTimeFormatted { get => _workEndTimeFormatted; set { _workEndTimeFormatted = value; OnPropertyChanged(); } }

    /// <summary>
    /// Отображение баланса времени
    /// </summary>
    public string TimeBalanceFormatted { get => _timeBalanceFormatted; set { _timeBalanceFormatted = value; OnPropertyChanged(); } }

    /// <summary>
    /// Флаг для отображения: рабочий день завершен
    /// </summary>
    public bool IsWorkCompleted
    {
        get => _isWorkCompleted;
        set { _isWorkCompleted = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsCompleteButtonVisible)); }
    }

    /// <summary>
    /// Флаг для отображения кнопки «Завершение работы» (видна, если Время завершения == null)
    /// </summary>
    public bool IsCompleteButtonVisible => !_isWorkCompleted;
    
    /// <summary>
    /// Флаг для отображения: Был ли обед
    /// </summary>
    public bool IsLunchIncluded
    {
        get => _isLunchIncluded;
        set
        {
            _isLunchIncluded = value;
            OnPropertyChanged();
            UpdateLunchStatusInDbAsync(_cts.Token).ConfigureAwait(false);
            RecalculateWorkDayPlan();
        }
    }

    // Отображение корректировки времени
    public string AdjustHours { get => _adjustHours; set { _adjustHours = value; OnPropertyChanged(); } }
    public string AdjustMinutes { get => _adjustMinutes; set { _adjustMinutes = value; OnPropertyChanged(); } }
    public string AdjustSeconds { get => _adjustSeconds; set { _adjustSeconds = value; OnPropertyChanged(); } }
    public bool IsAdjustPositive { 
        get => _isAdjustPositive; 
        set { _isAdjustPositive = value; OnPropertyChanged(); OnPropertyChanged(nameof(ApplyEditTimeText)); } }

    public string ApplyEditTimeText => IsAdjustPositive ? "Прибавить" : "Вычесть";

    /// <summary>
    /// Открыто ли меню шестеренки (выбор изменяемого поля)
    /// </summary>
    public bool IsSettingsMenuOpen { get => _isSettingsMenuOpen; set { _isSettingsMenuOpen = value; OnPropertyChanged(); } }

    /// <summary>
    /// Открыта ли модалка изменения времени (переиспользуется для начала/пауз/баланса)
    /// </summary>
    public bool IsSettingPopupOpen { get => _isSettingPopupOpen; set { _isSettingPopupOpen = value; OnPropertyChanged(); } }

    /// <summary>
    /// Ключ выбранного для изменения поля: start / pause / balance
    /// </summary>
    public string SelectedEditField { get => _selectedEditField; set { _selectedEditField = value; OnPropertyChanged(); } }

    /// <summary>
    /// Заголовок модалки изменения времени
    /// </summary>
    public string SettingEditTitle { get => _settingEditTitle; set { _settingEditTitle = value; OnPropertyChanged(); } }

    private int _editHours;
    private int _editMinutes;
    private int _editSeconds;

    public int EditHours { get => _editHours; set { _editHours = value; OnPropertyChanged(); } }
    public int EditMinutes { get => _editMinutes; set { _editMinutes = value; OnPropertyChanged(); } }
    public int EditSeconds { get => _editSeconds; set { _editSeconds = value; OnPropertyChanged(); } }

    /* -------------- Модалка звукового сигнала (неблокирующая) -------------- */

    private bool _isAlertPopupOpen;
    private string _alertMessage = string.Empty;

    /// <summary>
    /// Открыта ли модалка звукового сигнала (обед / завершение работы).
    /// Не блокирует глобальный таймер (в отличие от MessageBox.Show).
    /// </summary>
    public bool IsAlertPopupOpen { get => _isAlertPopupOpen; set { _isAlertPopupOpen = value; OnPropertyChanged(); } }

    /// <summary>
    /// Текст сообщения в модалке звукового сигнала
    /// </summary>
    public string AlertMessage { get => _alertMessage; set { _alertMessage = value; OnPropertyChanged(); } }

    /* -------------- Неблокирующая модалка сообщений/подтверждений -------------- */

    private bool _isMessagePopupOpen;
    private string _messagePopupTitle = string.Empty;
    private string _messagePopupText = string.Empty;
    private bool _messagePopupShowCancel;
    private Action<bool>? _messagePopupCallback;

    /// <summary>
    /// Открыта ли неблокирующая модалка сообщения/подтверждения
    /// </summary>
    public bool IsMessagePopupOpen { get => _isMessagePopupOpen; set { _isMessagePopupOpen = value; OnPropertyChanged(); } }

    /// <summary>
    /// Заголовок модалки сообщения
    /// </summary>
    public string MessagePopupTitle { get => _messagePopupTitle; set { _messagePopupTitle = value; OnPropertyChanged(); } }

    /// <summary>
    /// Текст модалки сообщения
    /// </summary>
    public string MessagePopupText { get => _messagePopupText; set { _messagePopupText = value; OnPropertyChanged(); } }

    /// <summary>
    /// Показывать ли кнопку «Отмена» (для подтверждений Yes/No)
    /// </summary>
    public bool MessagePopupShowCancel { get => _messagePopupShowCancel; set { _messagePopupShowCancel = value; OnPropertyChanged(); } }

    /* -------------- Настройки мелодий сигналов (шестеренка) -------------- */

    private bool _isSoundSettingsOpen;

    /// <summary>
    /// Открыта ли модалка выбора мелодий сигналов
    /// </summary>
    public bool IsSoundSettingsOpen { get => _isSoundSettingsOpen; set { _isSoundSettingsOpen = value; OnPropertyChanged(); } }

    private string _lunchSoundPathDisplay = string.Empty;
    private string _endWorkSoundPathDisplay = string.Empty;

    /// <summary>
    /// Отображаемый путь к мелодии «Обед»
    /// </summary>
    public string LunchSoundPathDisplay { get => _lunchSoundPathDisplay; set { _lunchSoundPathDisplay = value; OnPropertyChanged(); } }

    /// <summary>
    /// Отображаемый путь к мелодии «Завершение работы»
    /// </summary>
    public string EndWorkSoundPathDisplay { get => _endWorkSoundPathDisplay; set { _endWorkSoundPathDisplay = value; OnPropertyChanged(); } }

    public ICommand AddCommand { get; }
    public ICommand ToggleTimerCommand { get; }
    public ICommand AddSubTaskCommand { get; }

    // Команды удаления задач
    public ICommand DeleteTaskCommand { get; }
    public ICommand DeleteSubTaskCommand { get; }

    // Команды корректировки времени
    public ICommand IncreaseTimeCommand { get; }
    public ICommand DecreaseTimeCommand { get; }
    public ICommand SaveSubtaskTimeCommand { get; }
    public ICommand ApplyTimeAdjustmentCommand { get; }

    // Команда завершения рабочего дня
    public ICommand CompleteWorkCommand { get; }

    // Команды для редактирования названий
    public ICommand EditSubTaskNameCommand { get; }
    public ICommand EditTaskNameCommand { get; }

    // Команды настроек дня (шестеренка): время начала / паузы / баланс
    public ICommand OpenSettingsMenuCommand { get; }
    public ICommand EditStartTimeCommand { get; }
    public ICommand EditPauseCommand { get; }
    public ICommand EditBalanceCommand { get; }
    public ICommand ApplySettingTimeCommand { get; }

    // Команды модалки звукового сигнала
    public ICommand AlertDismissCommand { get; }
    public ICommand AlertSnoozeCommand { get; }

    // Команды неблокирующей модалки сообщений
    public ICommand MessagePopupOkCommand { get; }
    public ICommand MessagePopupCancelCommand { get; }

    // Команды выбора мелодий сигналов (шестеренка)
    public ICommand OpenSoundSettingsCommand { get; }
    public ICommand CloseSoundSettingsCommand { get; }
    public ICommand BrowseLunchSoundCommand { get; }
    public ICommand BrowseEndWorkSoundCommand { get; }
    public ICommand ResetLunchSoundCommand { get; }
    public ICommand ResetEndWorkSoundCommand { get; }

    public MainViewModel(
        ITaskRepository taskRepository,
        ISubTaskRepository subTaskRepository,
        IGeneralInfoTimeDayRepository generalInfoTimeDayRepository,
        IAppSettingsRepository appSettingsRepository,
        IDayLogService dayLogService,
        TaskManagementService taskManagementService,
        TimeCalculationService timeCalculationService)
    {
        _taskRepository = taskRepository;
        _subTaskRepository = subTaskRepository;
        _generalInfoTimeDayRepository = generalInfoTimeDayRepository;
        _appSettingsRepository = appSettingsRepository;
        _dayLogService = dayLogService;
        _taskManagementService = taskManagementService;
        _timeCalcService = timeCalculationService;

        _mediaPlayer = new MediaPlayer();

        AddCommand = new RelayCommand<object>(async _ => await AddTaskAsync(_cts.Token));
        ToggleTimerCommand = new RelayCommand<SubTaskLog>(async (subTask) => await ToggleTimerAsync(subTask, _cts.Token));
        AddSubTaskCommand = new RelayCommand<TaskModel>(async (task) => await AddSubTaskAsync(task, _cts.Token));
        EditSubTaskNameCommand = new RelayCommand<SubTaskLog>(async (subTask) => await EditSubTaskNameAsync(subTask, _cts.Token));
        EditTaskNameCommand = new RelayCommand<TaskModel>(async (task) => await EditTaskNameAsync(task, _cts.Token));

        DeleteTaskCommand = new RelayCommand<TaskModel>(async task => await DeleteTaskAsync(task, _cts.Token));
        DeleteSubTaskCommand = new RelayCommand<SubTaskLog>(async subTask => await DeleteSubTaskAsync(subTask, _cts.Token));

        IncreaseTimeCommand = new RelayCommand<SubTaskLog>(ExecuteIncreaseTime);
        DecreaseTimeCommand = new RelayCommand<SubTaskLog>(ExecuteDecreaseTime);
        SaveSubtaskTimeCommand = new RelayCommand<SubTaskLog>(async (subTask) => await ExecuteSaveSubtaskTimeAsync(subTask));
        ApplyTimeAdjustmentCommand = new RelayCommand<SubTaskLog>(async subTask => await ApplyTimeAdjustmentAsync(subTask, _cts.Token));

        CompleteWorkCommand = new RelayCommand<object>(async _ => await CompleteWorkDayAsync(_cts.Token));

        OpenSettingsMenuCommand = new RelayCommand<object>(_ => IsSettingsMenuOpen = !IsSettingsMenuOpen);
        EditStartTimeCommand = new RelayCommand<object>(_ => OpenFieldEditor("start", "Изменение времени начала"));
        EditPauseCommand = new RelayCommand<object>(_ => OpenFieldEditor("pause", "Изменение времени пауз"));
        EditBalanceCommand = new RelayCommand<object>(_ => OpenFieldEditor("balance", "Изменение баланса времени"));
        ApplySettingTimeCommand = new RelayCommand<string>(async field => await ApplySettingTimeAsync(field, _cts.Token));

        AlertDismissCommand = new RelayCommand<object>(_ => DismissAlert());
        AlertSnoozeCommand = new RelayCommand<object>(_ => SnoozeAlert());

        MessagePopupOkCommand = new RelayCommand<object>(_ => ResolveMessagePopup(true));
        MessagePopupCancelCommand = new RelayCommand<object>(_ => ResolveMessagePopup(false));

        OpenSoundSettingsCommand = new RelayCommand<object>(_ => { IsSettingsMenuOpen = false; IsSoundSettingsOpen = true; });
        CloseSoundSettingsCommand = new RelayCommand<object>(_ => IsSoundSettingsOpen = false);
        BrowseLunchSoundCommand = new RelayCommand<object>(async _ => await BrowseSoundAsync(true));
        BrowseEndWorkSoundCommand = new RelayCommand<object>(async _ => await BrowseSoundAsync(false));
        ResetLunchSoundCommand = new RelayCommand<object>(async _ => await ResetSoundAsync(true));
        ResetEndWorkSoundCommand = new RelayCommand<object>(async _ => await ResetSoundAsync(false));
    }

    public async Task Initialize()
    {
        SetupGlobalTimer();
        await LoadAppSettingsAsync(_cts.Token);
        await LoadTasksAndLogsAsync(_cts.Token);
    }

    /// <summary>
    /// Чистое время работы с начала дня (без пауз), сек
    /// </summary>
    private int GetNetWorkSeconds()
    {
        if (_currentDayInfo?.WorkStartTime == null) return 0;

        var elapsed = (int)(DateTime.UtcNow - _currentDayInfo.WorkStartTime.Value).TotalSeconds;

        var pauses = _currentDayInfo.TotalPauseSeconds;

        // Если пауза идет прямо сейчас — учитываем её длительность
        if (_pauseStartedAt != null)
            pauses += (int)(DateTime.UtcNow - _pauseStartedAt.Value).TotalSeconds;

        return Math.Max(0, elapsed - pauses);
    }

    /// <summary>
    /// Проверка порогов 4 и 8 часов: звуковой сигнал + уведомление (по одному разу за день).
    /// Время берётся из суммы секунд «Всего за день» (то же значение, что в TotalTimeFormatted),
    /// чтобы сигнал не срабатывал раньше, чем на экране появится 4:00:00 / 8:00:00.
    /// </summary>
    private void CheckWorkTimeSignals()
    {
        if (_currentDayInfo?.WorkStartTime == null || IsWorkCompleted) return;

        // Пока открыта модалка сигнала — не перекрываем её новым сигналом
        if (IsAlertPopupOpen) return;

        var net = _totalWorkSeconds;

        if (!_lunchAlertShown && net >= 4 * 3600)
        {
            _lunchAlertShown = true;
            _pendingAlertType = "lunch";
            PlayAlert("lunch", "Прошло 4 часа рабочего времени — время на обед!");
        }

        if (!_endAlertShown && net >= 8 * 3600)
        {
            _endAlertShown = true;
            _pendingAlertType = "end";
            PlayAlert("end", "Прошло 8 часов — рабочий день можно завершать!");
        }
    }

    /// <summary>
    /// Воспроизведение звукового сигнала (mp3) и показ неблокирующей модалки.
    /// В отличие от MessageBox.Show не останавливает глобальный таймер.
    /// </summary>
    private void PlayAlert(string type, string message)
    {
        PlayAlertSound(type);

        AlertMessage = message;
        IsAlertPopupOpen = true;
    }

    /// <summary>
    /// Проигрывание mp3-мелодии сигнала (обед / завершение работы).
    /// </summary>
    private void PlayAlertSound(string type)
    {
        if (_mediaPlayer == null) return;

        var path = type == "lunch" ? GetLunchSoundPath() : GetEndWorkSoundPath();

        try
        {
            if (File.Exists(path))
            {
                _mediaPlayer.Stop();
                _mediaPlayer.Open(new Uri(path, UriKind.Absolute));
                _mediaPlayer.Play();
            }
            else
            {
                // Файл недоступен — fallback на системный звук
                System.Media.SystemSounds.Exclamation.Play();
            }
        }
        catch
        {
            System.Media.SystemSounds.Exclamation.Play();
        }
    }

    /// <summary>
    /// Остановить проигрывание сигнала и закрыть модалку («Завершить»).
    /// </summary>
    private void DismissAlert()
    {
        _mediaPlayer?.Stop();
        IsAlertPopupOpen = false;
    }

    /// <summary>
    /// Отложить сигнал на 5 минут: остановить звук, закрыть модалку, перезапустить через 5 минут.
    /// </summary>
    private void SnoozeAlert()
    {
        _mediaPlayer?.Stop();
        IsAlertPopupOpen = false;

        var type = _pendingAlertType;

        _snoozeTimer?.Stop();
        _snoozeTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        _snoozeTimer.Tick += (s, e) =>
        {
            _snoozeTimer?.Stop();
            // Повторяем сигнал независимо от порога (пользователь явно отложил)
            PlayAlert(type, type == "lunch"
                ? "Прошло 4 часа рабочего времени — время на обед!"
                : "Прошло 8 часов — рабочий день можно завершать!");
        };
        _snoozeTimer.Start();
    }

    /// <summary>
    /// Показать неблокирующую модалку сообщения (замена MessageBox.Show во время работы таймера).
    /// </summary>
    private void ShowMessagePopup(string title, string text, bool showCancel, Action<bool>? callback)
    {
        MessagePopupTitle = title;
        MessagePopupText = text;
        MessagePopupShowCancel = showCancel;
        _messagePopupCallback = callback;
        IsMessagePopupOpen = true;
    }

    /// <summary>
    /// Закрыть модалку сообщения и вызвать колбэк с результатом.
    /// </summary>
    private void ResolveMessagePopup(bool result)
    {
        IsMessagePopupOpen = false;
        var callback = _messagePopupCallback;
        _messagePopupCallback = null;
        callback?.Invoke(result);
    }

    /// <summary>
    /// Актуальный путь к мелодии «Обед» (из настроек либо встроенная по умолчанию).
    /// </summary>
    private string GetLunchSoundPath() =>
        string.IsNullOrWhiteSpace(_appSettings.LunchSoundPath) ? DefaultLunchSoundPath : _appSettings.LunchSoundPath;

    /// <summary>
    /// Актуальный путь к мелодии «Завершение работы» (из настроек либо встроенная по умолчанию).
    /// </summary>
    private string GetEndWorkSoundPath() =>
        string.IsNullOrWhiteSpace(_appSettings.EndWorkSoundPath) ? DefaultEndWorkSoundPath : _appSettings.EndWorkSoundPath;

    /// <summary>
    /// Загрузка глобальных настроек (путей к мелодиям) и отражение их в UI.
    /// </summary>
    private async Task LoadAppSettingsAsync(CancellationToken ct)
    {
        _appSettings = await _appSettingsRepository.GetOrCreateAsync(ct);
        UpdateSoundDisplay();
    }

    /// <summary>
    /// Обновляет отображаемые пути к мелодиям в UI.
    /// </summary>
    private void UpdateSoundDisplay()
    {
        LunchSoundPathDisplay = FormatSoundDisplay(_appSettings.LunchSoundPath, DefaultLunchSoundPath);
        EndWorkSoundPathDisplay = FormatSoundDisplay(_appSettings.EndWorkSoundPath, DefaultEndWorkSoundPath);
    }

    /// <summary>
    /// Формирует человекочитаемое отображение пути к мелодии.
    /// </summary>
    private static string FormatSoundDisplay(string? configured, string defaultPath)
    {
        if (string.IsNullOrWhiteSpace(configured))
            return $"(по умолчанию) {Path.GetFileName(defaultPath)}";

        return Path.GetFileName(configured);
    }

    /// <summary>
    /// Выбор мелодии на компьютере через диалог и сохранение в БД.
    /// </summary>
    /// <param name="isLunch">true — мелодия обеда, false — мелодия завершения работы</param>
    private async Task BrowseSoundAsync(bool isLunch)
    {
        var dialog = new OpenFileDialog
        {
            Title = isLunch ? "Выберите мелодию сигнала «Обед»" : "Выберите мелодию сигнала «Завершение работы»",
            Filter = "Аудиофайлы (*.mp3;*.wav;*.wma)|*.mp3;*.wav;*.wma|Все файлы (*.*)|*.*"
        };

        if (dialog.ShowDialog() != true) return;

        if (isLunch) _appSettings.LunchSoundPath = dialog.FileName;
        else _appSettings.EndWorkSoundPath = dialog.FileName;

        await _appSettingsRepository.SaveAsync(_appSettings, _cts.Token);
        UpdateSoundDisplay();
    }

    /// <summary>
    /// Сброс мелодии к встроенной по умолчанию и сохранение в БД.
    /// </summary>
    private async Task ResetSoundAsync(bool isLunch)
    {
        if (isLunch) _appSettings.LunchSoundPath = null;
        else _appSettings.EndWorkSoundPath = null;

        await _appSettingsRepository.SaveAsync(_appSettings, _cts.Token);
        UpdateSoundDisplay();
    }

    /// <summary>
    /// Открытие модалки изменения выбранного поля (переиспользует попап корректировки времени)
    /// </summary>
    private void OpenFieldEditor(string field, string title)
    {
        SelectedEditField = field;
        SettingEditTitle = title;

        // Сбрасываем поля формы в нейтральное состояние
        EditHours = 0;
        EditMinutes = 0;
        EditSeconds = 0;
        _isAdjustPositive = true;
        OnPropertyChanged(nameof(IsAdjustPositive));
        OnPropertyChanged(nameof(ApplyEditTimeText));

        IsSettingsMenuOpen = false;
        IsSettingPopupOpen = true;
    }

    /// <summary>
    /// Применение корректировки к выбранному полю: время начала / паузы / баланс
    /// </summary>
    private async Task ApplySettingTimeAsync(string? field, CancellationToken ct)
    {
        int delta = EditHours * 3600 + EditMinutes * 60 + EditSeconds;
        if (delta == 0)
        {
            IsSettingPopupOpen = false;
            return;
        }

        if (!IsAdjustPositive) delta = -delta;

        switch (field)
        {
            case "start":
                if (_currentDayInfo?.WorkStartTime == null)
                {
                    ShowMessagePopup("Изменение времени начала", "Время начала работы ещё не зафиксировано.", false, null);
                    return;
                }
                _currentDayInfo.WorkStartTime = _currentDayInfo.WorkStartTime.Value.AddSeconds(delta);
                await _generalInfoTimeDayRepository.AddOrUpdateGeneralInfoAsync(_currentDayInfo, ct);
                break;

            case "pause":
                if (_currentDayInfo == null)
                {
                    ShowMessagePopup("Изменение пауз", "Информация по этому дню ещё не создана.", false, null);
                    return;
                }
                _currentDayInfo.TotalPauseSeconds = Math.Max(0, _currentDayInfo.TotalPauseSeconds + delta);
                await _generalInfoTimeDayRepository.AddOrUpdateGeneralInfoAsync(_currentDayInfo, ct);
                break;

            case "balance":
                await _dayLogService.AddBalanceDeltaAsync(delta, ct);
                break;

            default:
                return;
        }

        // Сбрасываем поля формы и закрываем модалку
        EditHours = 0;
        EditMinutes = 0;
        EditSeconds = 0;
        IsSettingPopupOpen = false;

        await LoadDayLogsAsync(ct);
    }

    /// <summary>
    /// Установка глобального таймера
    /// </summary>
    private void SetupGlobalTimer()
    {
        // Один таймер на всё приложение вместо таймера в каждом объекте
        _globalTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _globalTimer.Tick += async (s, e) =>
        {
            // Проверка звуковых сигналов (обед 4ч / завершение 8ч) на каждом тике
            CheckWorkTimeSignals();

            if (_activeSubTask != null)
            {
                _activeSubTask.SecondsSpent++;

                // Пересчитываем сумму для родительской задачи и общий итог
                var parent = Tasks.FirstOrDefault(t => t.Id == _activeSubTask.TaskId);
                if (parent != null) parent.TotalDaySeconds = parent.SubTasks.Sum(s => s.SecondsSpent);

                CalculateTotalTime();

                // Оптимизация аллокаций и диска: батчинг. Сохраняем в БД каждые 10 секунд или при стопе
                if (_activeSubTask.SecondsSpent % 10 == 0)
                {
                    await SaveCurrentProgressAsync();
                }
            }
        };
    }

    /// <summary>
    /// Загружаем задачи и подзадачи на выбранную в UI дату
    /// </summary>
    private async Task LoadTasksAndLogsAsync(CancellationToken ct)
    {
        // Выбранная дата в UI
        var selectedDateUi = DateOnly.FromDateTime(SelectedDate);

        await _taskManagementService.LoadTasksAndLogsAsync(Tasks, selectedDateUi, ct);

        CalculateTotalTime();

        await LoadDayLogsAsync(ct);
    }

    /// <summary>
    /// Загружаем общую информацию времени по дню
    /// </summary>
    private async Task LoadDayLogsAsync(CancellationToken ct)
    {
        var selectedDateUi = DateOnly.FromDateTime(SelectedDate);

        _currentDayInfo = await _generalInfoTimeDayRepository.GetGeneralInfoTimeDayAsync(selectedDateUi, ct);

        if (_currentDayInfo != null)
        {
            StartTimeFormatted = _currentDayInfo.WorkStartTime?.ToLocalTime().ToString(@"HH\:mm\:ss") ?? "--:--:--";
            //TotalPauseFormatted = TimeCalculationService.FormatTime(_currentDayInfo.TotalPauseSeconds);
            
            // Обновляем флаг обеда из БД
            _isLunchIncluded = _currentDayInfo.HasLunch;

            // Восстанавливаем время начала паузы из БД (если рабочий день не завершен)
            _pauseStartedAt = _currentDayInfo.WorkEndTime == null ? _currentDayInfo.PauseStartedAt : null;

            // Если порог уже пройден — не воспроизводим сигнал заново после перезапуска.
            // Порог сверяем со значением «Всего за день» (_totalWorkSeconds), как и при живом расчёте.
            var net = _totalWorkSeconds;
            _lunchAlertShown = net >= 4 * 3600;
            _endAlertShown = net >= 8 * 3600;
        }
        else
        {
            StartTimeFormatted = "--:--:--";
            TotalPauseFormatted = "00:00:00";
            _pauseStartedAt = null;
            _lunchAlertShown = false;
            _endAlertShown = false;
        }

        // Баланс времени — накопленный за все дни (читаем из синглтон-таблицы, O(1))
        await LoadTotalBalanceAsync(ct);

        UpdateWorkEndState();

        RecalculateWorkDayPlan();
    }

    /// <summary>
    /// Загружает и отображает накопленный баланс времени за все дни.
    /// </summary>
    private async Task LoadTotalBalanceAsync(CancellationToken ct)
    {
        var totalSeconds = await _dayLogService.GetTotalBalanceAsync(ct);
        TimeBalanceFormatted = TimeCalculationService.FormatSignedTime(totalSeconds);
    }

    private void CancelAndReload()
    {
        _cts.Cancel();
        _cts = new CancellationTokenSource();
        _ = LoadTasksAndLogsAsync(_cts.Token);
    }

    /// <summary>
    /// Добавление основной задачи
    /// </summary>
    private async Task AddTaskAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(NewTaskName)) return;

        var task = await _taskManagementService.AddTaskAsync(NewTaskName, ct);

        // Добавляем подзадачу на UI
        task.TotalDaySeconds = 0;

        // Добавляем в начало списка
        Tasks.Insert(0, task);
        NewTaskName = string.Empty;
    }

    /// <summary>
    /// Добавление подзадачи
    /// </summary>
    private async Task AddSubTaskAsync(TaskModel? parentTask, CancellationToken ct)
    {
        if (parentTask == null) return;

        // Используем стандартный InputBox от VB для быстрого ввода без создания лишних окон/попапов (Самый простой вариант)
        string subTaskName = Microsoft.VisualBasic.Interaction.InputBox("Введите название подзадачи:", "Новая подзадача");
        if (string.IsNullOrWhiteSpace(subTaskName)) return;

        var subTask = await _taskManagementService.AddSubTaskAsync(parentTask, subTaskName, ct);

        // Если мы сейчас смотрим сегодняшний день — сразу добавляем в интерфейс
        if (SelectedDate.Date == DateTime.Today)
        {
            // Добавляем в начало списка
            parentTask.SubTasks.Insert(0, subTask);
        }
    }

    /// <summary>
    /// Включение/выключение таймера
    /// </summary>
    private async Task ToggleTimerAsync(SubTaskLog? subTask, CancellationToken ct)
    {
        if (subTask == null) return;
        
        // Если рабочий день завершен таймер не запускаем
        if (_currentDayInfo?.WorkEndTime != null) return;

        if (subTask.IsRunning)
        {
            subTask.IsRunning = false;
            subTask.LastUpdatedAt = DateTime.UtcNow;
            _activeSubTask = null;
            _globalTimer?.Stop();

            await _subTaskRepository.UpdateSubTaskLogAsync(subTask, ct);

            // Фиксируем старт паузы и сохраняем в БД
            _pauseStartedAt = DateTime.UtcNow;

            if (_currentDayInfo != null)
            {
                _currentDayInfo.PauseStartedAt = _pauseStartedAt;
                await _generalInfoTimeDayRepository.AddOrUpdateGeneralInfoAsync(_currentDayInfo, ct);
            }
        }
        else
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

            // Запускаем рабочий день в БД
            _currentDayInfo = await _dayLogService.StartWorkDayAsync(_currentDayInfo, today, ct);

            if (_pauseStartedAt != null)
            {
                var pauseDuration = (int)(DateTime.UtcNow - _pauseStartedAt.Value).TotalSeconds;
                //await _dayLogService.AddPauseTimeAsync(today, pauseDuration, ct);
                _currentDayInfo.TotalPauseSeconds += pauseDuration;
                _pauseStartedAt = null;
                _currentDayInfo.PauseStartedAt = null;
                await _generalInfoTimeDayRepository.AddOrUpdateGeneralInfoAsync(_currentDayInfo!, ct);
            }

            // Останавливаем любую другую работающую подзадачу
            if (_activeSubTask != null)
            {
                _activeSubTask.IsRunning = false;
                _activeSubTask.LastUpdatedAt = DateTime.UtcNow;
                await _subTaskRepository.UpdateSubTaskLogAsync(_activeSubTask, ct);
            }

            // Переключаем на сегодняшний день, если запуск идет из прошлого
            if (SelectedDate != DateTime.Today) SelectedDate = DateTime.Today;

            // Изменяем новую запущенную задачу
            _activeSubTask = subTask;
            _activeSubTask.IsRunning = true;
            _activeSubTask.LastUpdatedAt = DateTime.UtcNow;

            await _subTaskRepository.AddOrUpdateSubTaskLogAsync(_activeSubTask, ct);

            _globalTimer?.Start();
        }

        await SortSubtasksOnlyAsync(subTask, ct);

        await LoadDayLogsAsync(ct);
    }

    /// <summary>
    /// Сортируем только подзадачи внутри родителя
    /// </summary>
    /// <param name="activeSubTask"></param>
    private async Task SortSubtasksOnlyAsync(SubTaskLog activeSubTask, CancellationToken ct)
    {
        var uiParent = Tasks.FirstOrDefault(t => t.Id == activeSubTask.TaskId);

        if (uiParent != null)
        {
            if (uiParent.SubTasks.Count > 1)
            {
                uiParent.SubTasks.Remove(activeSubTask);
                uiParent.SubTasks.Insert(0, activeSubTask);
            }

            // Тихо обновляем дату апдейта родителя в БД
            var dbParent = await _taskRepository.GetTaskByIdAsync(activeSubTask.TaskId, ct);

            if (dbParent != null)
            {
                dbParent.LastUpdatedAt = DateTime.UtcNow;
                await _taskRepository.UpdateTaskAsync(dbParent, ct);
            }

            // Обновляем дату апдейта активной подзадачи в БД
            activeSubTask.LastUpdatedAt = DateTime.UtcNow;
            await _subTaskRepository.UpdateSubTaskLogAsync(activeSubTask, ct);
        }
    }

    /// <summary>
    /// Обновляет состояние «Завершение работы» на текущий день (кнопка/время)
    /// </summary>
    private void UpdateWorkEndState()
    {
        var endTime = _currentDayInfo?.WorkEndTime;

        IsWorkCompleted = endTime != null;
        WorkEndTimeFormatted = endTime?.ToLocalTime().ToString(@"HH\:mm\:ss") ?? "--:--:--";
    }

    /// <summary>
    /// Завершение рабочего дня: фиксируем текущее время в «Фактическое завершение»
    /// </summary>
    private async Task CompleteWorkDayAsync(CancellationToken ct)
    {
        var selectedDateUi = DateOnly.FromDateTime(SelectedDate);

        // Останавливаем активный таймер, если он идет
        if (_activeSubTask != null)
        {
            _activeSubTask.IsRunning = false;
            _activeSubTask.LastUpdatedAt = DateTime.UtcNow;
            await _subTaskRepository.UpdateSubTaskLogAsync(_activeSubTask, ct);
            _activeSubTask = null;
            _globalTimer?.Stop();
        }

        // Если сейчас идет пауза — фиксируем её длительность
        if (_pauseStartedAt != null && _currentDayInfo != null)
        {
            _currentDayInfo.TotalPauseSeconds += (int)(DateTime.UtcNow - _pauseStartedAt.Value).TotalSeconds;
            _currentDayInfo.PauseStartedAt = null;
            _pauseStartedAt = null;
        }

        // Сохраняем старый баланс дня, чтобы корректно пересчитать накопленный итог
        // (при повторном завершении/пересчёте дня дельта будет равна изменению, а не полному значению)
        var oldDayBalance = _currentDayInfo?.TimeBalanceSeconds ?? 0;

        _currentDayInfo = await _dayLogService.CompleteWorkDayAsync(_currentDayInfo, selectedDateUi, ct);

        // Расчет баланса времени: затраченное время - 8 часов
        // (не доработанное время вычитается, переработанное — прибавляется)
        var spentSeconds = Tasks.Sum(t => t.TotalDaySeconds);
        var newDayBalance = spentSeconds - 8 * 3600;
        _currentDayInfo.TimeBalanceSeconds = newDayBalance;
        await _generalInfoTimeDayRepository.AddOrUpdateGeneralInfoAsync(_currentDayInfo, ct);

        // Прибавляем дельту к накопленному балансу за все дни (O(1), без суммирования всех дней)
        await _dayLogService.AddBalanceDeltaAsync(newDayBalance - oldDayBalance, ct);

        await LoadDayLogsAsync(ct);
    }

    /// <summary>
    /// Расчет прогнозного времени завершения рабочего дня
    /// </summary>
    private void RecalculateWorkDayPlan()
    {
        if (_currentDayInfo == null || _currentDayInfo.WorkStartTime == null)
        {
            EstimatedEndTimeFormatted = "--:--:--";
            return;
        }

        var totalPauseSec = _currentDayInfo.TotalPauseSeconds;

        // Если прямо сейчас идет пауза (таймер выключен), учитываем текущий простой в реальном времени.
        // Если рабочий день завершен — время пауз не считаем
        if (!_isWorkCompleted && _activeSubTask is null && _pauseStartedAt != null)
        {
            totalPauseSec += (int)(DateTime.UtcNow - _pauseStartedAt.Value).TotalSeconds;
        }

        EstimatedEndTimeFormatted = _timeCalcService
            .CalculateEstimatedEndTime(_currentDayInfo.WorkStartTime.Value, totalPauseSec, IsLunchIncluded);

        TotalPauseFormatted = TimeCalculationService.FormatTime(totalPauseSec);
    }

    /// <summary>
    /// Применение ручной корректировки времени через Попап
    /// </summary>
    /// <param name="subTask"></param>
    private async Task ApplyTimeAdjustmentAsync(SubTaskLog? subTask, CancellationToken ct)
    {
        if (subTask == null) return;

        if (!int.TryParse(AdjustHours, out int h) || !int.TryParse(AdjustMinutes, out int m) || !int.TryParse(AdjustSeconds, out int s))
        {
            ShowMessagePopup("Корректировка времени", "Введите корректные числовые значения!", false, null);
            return;
        }

        _timeCalcService.ApplyTimeAdjustment(subTask, h, m, s, IsAdjustPositive);
        await _subTaskRepository.UpdateSubTaskLogAsync(subTask, ct);

        var parent = Tasks.FirstOrDefault(t => t.Id == subTask.TaskId);
        if (parent != null)
        {
            parent.TotalDaySeconds = parent.SubTasks.Sum(st => st.SecondsSpent);
        }

        CalculateTotalTime();

        // Сбрасываем поля формы
        AdjustHours = "0";
        AdjustMinutes = "0";
        AdjustSeconds = "0";
        ShowMessagePopup("Корректировка времени", "Время успешно скорректировано!", false, null);

        RecalculateWorkDayPlan();
    }

    /// <summary>
    /// Удаление родительской задачи вместе с подзадачами
    /// </summary>
    /// <param name="task"></param>
    private async Task DeleteTaskAsync(TaskModel? task, CancellationToken ct)
    {
        if (task == null) return;

        // Неблокирующее подтверждение (не останавливает глобальный таймер)
        ShowMessagePopup(
            "Удаление задачи",
            $"Вы уверены, что хотите удалить задачу '{task.Name}' и всю историю её подзадач?",
            true,
            async confirmed =>
            {
                if (!confirmed) return;

                await _taskRepository.DeleteTaskCascadingAsync(task.Id, ct);

                Tasks.Remove(task);
                CalculateTotalTime();
                RecalculateWorkDayPlan();
            });

        await Task.CompletedTask;
    }

    /// <summary>
    /// Удаление конкретной подзадачи
    /// </summary>
    /// <param name="subTask"></param>
    private async Task DeleteSubTaskAsync(SubTaskLog? subTask, CancellationToken ct)
    {
        if (subTask == null) return;

        // Неблокирующее подтверждение (не останавливает глобальный таймер)
        ShowMessagePopup(
            "Удаление подзадачи",
            $"Удалить подзадачу '{subTask.DisplayName}'?",
            true,
            async confirmed =>
            {
                if (!confirmed) return;

                await _subTaskRepository.DeleteSubTaskLogAsync(subTask.Id, ct);

                var parent = Tasks.FirstOrDefault(t => t.Id == subTask.TaskId);
                if (parent != null)
                {
                    parent.SubTasks.Remove(subTask);
                    parent.TotalDaySeconds = parent.SubTasks.Sum(s => s.SecondsSpent);
                }
                CalculateTotalTime();
                RecalculateWorkDayPlan();
            });

        await Task.CompletedTask;
    }

    private async Task SaveCurrentProgressAsync(SubTaskLog? activeSubTask = null)
    {
        activeSubTask ??= _activeSubTask;

        if (activeSubTask == null || activeSubTask.Id == 0) return;
        
        await _subTaskRepository.UpdateSubTaskLogAsync(activeSubTask, _cts.Token);
    }

    private void CalculateTotalTime()
    {
        // Считаем сумму секунд ОДИН раз и из неё формируем и текст, и значение для порогов сигналов.
        // Так сигнал «Обед»/«Завершение» срабатывает ровно тогда, когда на экране «Всего за день»
        // показывает 4:00:00 / 8:00:00.
        _totalWorkSeconds = Tasks.Sum(t => t.TotalDaySeconds);
        TotalTimeFormatted = TimeCalculationService.FormatTime(_totalWorkSeconds);
    }

    /* -------------- Методы для корректировки времени через попап -------------- */

    /// <summary>
    /// Добавить время
    /// </summary>
    private void ExecuteIncreaseTime(SubTaskLog? subTask)
    {
        //if (subTask == null) return;
        _isAdjustPositive = true;
        OnPropertyChanged(nameof(IsAdjustPositive));
        OnPropertyChanged(nameof(ApplyEditTimeText));
        // Загружаем текущее время в поля ввода
        //var ts = TimeSpan.FromSeconds(subTask.SecondsSpent);
        //EditHours = ts.Hours;
        //EditMinutes = ts.Minutes;
        //EditSeconds = ts.Seconds;
    }

    /// <summary>
    /// Вычесть время
    /// </summary>
    /// <param name="subTask"></param>
    private void ExecuteDecreaseTime(SubTaskLog? subTask)
    {
        //if (subTask == null) return;
        _isAdjustPositive = false;
        OnPropertyChanged(nameof(IsAdjustPositive));
        OnPropertyChanged(nameof(ApplyEditTimeText));
        // Загружаем текущее время в поля ввода
        //var ts = TimeSpan.FromSeconds(subTask.SecondsSpent);
        //EditHours = ts.Hours;
        //EditMinutes = ts.Minutes;
        //EditSeconds = ts.Seconds;
    }

    private async Task ExecuteSaveSubtaskTimeAsync(SubTaskLog? subTask)
    {
        if (subTask == null) return;

        // Применяем ручную корректировку на основе значений из EditHours/EditMinutes/EditSeconds
        var ts = TimeSpan.FromSeconds(subTask.SecondsSpent);
        
        int totalAdjustmentSeconds = (EditHours * 3600) + (EditMinutes * 60) + EditSeconds;
        if (!_isAdjustPositive) totalAdjustmentSeconds *= -1;

        subTask.SecondsSpent = Math.Max(0, subTask.SecondsSpent + totalAdjustmentSeconds);
        subTask.LastUpdatedAt = DateTime.UtcNow;
        
        await _subTaskRepository.UpdateSubTaskLogAsync(subTask, _cts.Token);

        var parent = Tasks.FirstOrDefault(t => t.Id == subTask.TaskId);
        if (parent != null)
        {
            parent.TotalDaySeconds = parent.SubTasks.Sum(st => st.SecondsSpent);
        }

        CalculateTotalTime();
        RecalculateWorkDayPlan();

        // Сбрасываем поля формы
        EditHours = 0;
        EditMinutes = 0;
        EditSeconds = 0;
    }

    /// <summary>
    /// Обновить статус обеда в БД
    /// </summary>
    private async Task UpdateLunchStatusInDbAsync(CancellationToken ct)
    {
        if (_currentDayInfo == null) return;

        await _dayLogService.UpdateLunchStatusAsync(_currentDayInfo, _isLunchIncluded, ct);
    }

    /// <summary>
    /// Редактирование названия подзадачи
    /// </summary>
    private async Task EditSubTaskNameAsync(SubTaskLog? subTask, CancellationToken ct)
    {
        if (subTask == null) return;

        var originalName = subTask.Name;
        string? newName = Microsoft.VisualBasic.Interaction.InputBox(
            "Введите новое название подзадачи:",
            "Редактирование подзадачи",
            originalName ?? "");

        if (!string.IsNullOrEmpty(newName) && newName != originalName)
        {
            subTask.Name = newName;
            subTask.LastUpdatedAt = DateTime.UtcNow;
            await _subTaskRepository.UpdateSubTaskLogAsync(subTask, ct);
        }
    }

    /// <summary>
    /// Редактирование названия задачи
    /// </summary>
    private async Task EditTaskNameAsync(TaskModel? task, CancellationToken ct)
    {
        if (task == null) return;

        var originalName = task.Name;
        string? newName = Microsoft.VisualBasic.Interaction.InputBox(
            "Введите новое название задачи:",
            "Редактирование задачи",
            originalName);

        if (!string.IsNullOrEmpty(newName) && newName != originalName)
        {
            task.Name = newName;
            task.LastUpdatedAt = DateTime.UtcNow;
            await _taskRepository.UpdateTaskAsync(task, ct);
        }
    }

    public async Task CloseConnection()
    {
        _globalTimer?.Stop();
        _snoozeTimer?.Stop();
        _mediaPlayer?.Stop();
        _mediaPlayer?.Close();
        _cts.Cancel();
        await SaveCurrentProgressAsync();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string prop = "") =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}
