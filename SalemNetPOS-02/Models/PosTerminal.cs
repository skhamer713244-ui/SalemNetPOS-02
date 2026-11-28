using System.ComponentModel.DataAnnotations;

namespace SalemNetPOS_02.Models
{
    public class PosTerminal
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;         // رمز النقطة مثل POS-101
        [Required]
        public string TerminalName { get; set; } = string.Empty; // اسم المحل أو النقطة
        [Required]
        public string Username { get; set; } = string.Empty;     // اسم مستخدم الدخول
        [Required]
        public string Password { get; set; } = string.Empty;     // كلمة المرور
        public bool IsActive { get; set; } = true;               // حالة النقطة (تعمل / موقوفة)
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}