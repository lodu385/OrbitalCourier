using System;
using System.Collections;

namespace OrbitalCourier
{
    public static class VrStartup
    {
        // После разрыва сеанса Link освобождаем ресурсы неудачной попытки и повторяем подключение
        // Интервал между попытками отсчитываем по реальному времени даже во время паузы
        public static IEnumerator InitializeWhenAvailable(Func<IEnumerator> initialize,
            Func<bool> isInitialized, Action releaseFailedAttempt, Func<double> realtime)
        {
            while (!isInitialized())
            {
                yield return initialize();
                if (isInitialized()) yield break;
                releaseFailedAttempt();
                double retryAt = realtime() + 5;
                do { yield return null; } while (realtime() < retryAt);
            }
        }

        // Продолжаем передавать управление Unity на каждом кадре, пока среда XR не сообщит о готовности
        // Ожидание продолжается и после предупреждения, чтобы игрок мог надеть шлем позже
        public static IEnumerator WaitForDisplay(Func<bool> isRunning, Func<double> realtime, Action onSlowStart)
        {
            double began = realtime();
            bool warned = false;
            while (!isRunning())
            {
                if (!warned && realtime() - began >= 30)
                {
                    warned = true;
                    onSlowStart();
                }
                yield return null;
            }
        }
    }
}
