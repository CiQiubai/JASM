namespace JASM.ModManager.WinUI.Helpers
{
    /// <summary>
    /// 提供字符串格式化相关的辅助方法。
    /// </summary>
    public static class FormaterHelpers
    {
        /// <summary>
        /// 把距今经过的时间格式化为便于阅读的英文描述（如 "3 days ago"）。
        /// </summary>
        /// <param name="timeSinceAdded">自添加时间起经过的时间间隔。</param>
        /// <returns>格式化后的相对时间文本。</returns>
        public static string FormatTimeSinceAdded(TimeSpan timeSinceAdded)
        {
            // 按天、小时、分钟、秒的优先级依次匹配，取第一个非零单位；
            // 天数使用四舍五入后的总天数，其余单位使用时间间隔中的剩余分量。
            return timeSinceAdded switch
            {
                { Days: > 0 } => $"{Math.Round(timeSinceAdded.TotalDays)} days ago",
                { Hours: > 0 } => $"{timeSinceAdded.Hours} hours ago",
                { Minutes: > 0 } => $"{timeSinceAdded.Minutes} minutes ago",
                _ => $"{timeSinceAdded.Seconds} seconds ago"
            };
        }
    }
}