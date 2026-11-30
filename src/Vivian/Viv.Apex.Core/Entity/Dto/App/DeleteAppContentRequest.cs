using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.App
{
    public class DeleteAppContentRequest : VivApiRequest
    {
        public long ClientAppId { get; set; }

        public long Id { get; set; }

        public override string Validate()
        {
            if (ClientAppId <= 0)
                return "请指定应用";
            if (Id <= 0)
                return "请指定记录";
            return base.Validate();
        }
    }
}
