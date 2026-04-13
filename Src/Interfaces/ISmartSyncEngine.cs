using System;
using System.Threading.Tasks;

namespace Wisc.Mind.Application.Interfaces
{
    public interface ISmartSyncEngine
    {
        // الدالة الرئيسية التي تشغل عملية المزامنة لقاعدة بيانات معينة
        Task<bool> RunSyncAsync(Guid databaseId);
    }
}