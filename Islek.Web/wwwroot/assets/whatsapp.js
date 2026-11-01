// Text links cannot attach local files. File sharing uses the device share sheet.
export function whatsappTextUrl(text, phone = null) {
  const mobile = navigator.userAgentData?.mobile === true || /Android|iPhone|iPad|iPod/i.test(navigator.userAgent) ||
    (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
  const digits = typeof phone === 'string' && /^\+[1-9][0-9]{7,14}$/.test(phone) ? phone.slice(1) : null;
  const base = mobile ? `https://wa.me/${digits || ''}?text=` : `https://web.whatsapp.com/send?${digits ? 'phone=' + digits + '&' : ''}text=`;
  return base + encodeURIComponent(text);
}
export function canShareFile(file) {
  try { return window.isSecureContext && typeof navigator.share === 'function' && navigator.canShare?.({ files: [file] }) === true; }
  catch { return false; }
}
