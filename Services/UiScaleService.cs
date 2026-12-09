using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace BarcodePrint.Services
{
    /// <summary>
    /// 고해상도(4K/QHD 등) 모니터 환경에서 UI 전체 배율을 실시간으로 조정·공유하는 싱글톤 서비스
    /// </summary>
    public class UiScaleService : INotifyPropertyChanged
    {
        private static readonly Lazy<UiScaleService> _instance = new Lazy<UiScaleService>(() => new UiScaleService());
        public static UiScaleService Instance => _instance.Value;

        private double _scale = 1.0;

        public double Scale
        {
            get => _scale;
            private set
            {
                double clamped = Math.Max(0.8, Math.Min(1.5, Math.Round(value, 2)));
                if (Math.Abs(_scale - clamped) > 0.001)
                {
                    _scale = clamped;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(ScalePercent));
                    OnPropertyChanged(nameof(ScaleDisplayText));
                }
            }
        }

        public int ScalePercent => (int)Math.Round(_scale * 100.0);

        public string ScaleDisplayText => $"{ScalePercent}%";

        public void SetScale(double scale)
        {
            Scale = scale;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
