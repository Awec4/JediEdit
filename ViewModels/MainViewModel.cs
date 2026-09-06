using JediEdit.Models;
using JediEdit.Services;
using ReactiveUI;
using System;
using System.Reactive;
using System.Threading.Tasks;

namespace JediEdit.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        private readonly IFileService _fileService;

        public string Greeting => "Welcome to Avalonia!";

        private bool _isBusy;
        public bool IsBusy
        {
            get => _isBusy;
            set => this.RaiseAndSetIfChanged(ref _isBusy, value);
        }

        public ReactiveCommand<Unit, Unit> OpenZipFileCommand { get; }
        public ReactiveCommand<Unit, Unit> OpenTextFileCommand { get; }
        public ReactiveCommand<Unit, Unit> SettingsCommand { get; }

        public MainViewModel() : this(new FileService())
        {
        }

        public MainViewModel(IFileService fileService)
        {
            _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));

            OpenZipFileCommand = ReactiveCommand.CreateFromTask(OpenZipFilesAsync);
            OpenTextFileCommand = ReactiveCommand.CreateFromTask(OpenTextFilesAsync);
            SettingsCommand = ReactiveCommand.Create(ShowSettings);
        }

        private async Task OpenZipFilesAsync()
        {
            IsBusy = true;
            try
            {
                var files = await InteractionHelper.OpenZipFileAsync();
                if (files != null)
                {
                    foreach (var zipFile in files)
                    {
                        var mbchs = _fileService.OpenZipFile(zipFile);
                        FileDataStore.Instance.AddMbchFiles(mbchs);
                    }
                }
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task OpenTextFilesAsync()
        {
            IsBusy = true;
            try
            {
                var filePath = await InteractionHelper.OpenTextFileAsync();
                if (!string.IsNullOrEmpty(filePath))
                {
                    var content = await _fileService.OpenTextFileAsync(filePath);
                    // TODO: Process text file content
                }
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void ShowSettings()
        {
            // TODO: Implement settings dialog
        }
    }
}