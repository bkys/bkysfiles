use std::collections::HashMap;
use std::ffi::c_void;
use std::path::{Path, PathBuf};

use egui::TextureHandle;
use windows_sys::core::GUID;
use windows_sys::Win32::Foundation::HANDLE;
use windows_sys::Win32::Graphics::Gdi::{
    DeleteObject, GetDC, GetDIBits, GetObjectW, ReleaseDC, BITMAP, BITMAPINFO, BITMAPINFOHEADER,
    DIB_RGB_COLORS, HGDIOBJ,
};
use windows_sys::Win32::Storage::FileSystem::{
    GetDiskFreeSpaceExW, GetDriveTypeW, GetLogicalDriveStringsW, GetVolumeInformationW,
    FILE_ATTRIBUTE_DIRECTORY, FILE_ATTRIBUTE_NORMAL,
};
use windows_sys::Win32::System::Com::CoTaskMemFree;
use windows_sys::Win32::UI::Shell::{
    SHFileOperationW, SHGetFileInfoW, SHGetKnownFolderPath, ShellExecuteW, FO_DELETE, FOF_ALLOWUNDO,
    FOF_NOCONFIRMATION, FOF_NOERRORUI, FOF_SILENT, SHFILEINFOW, SHFILEOPSTRUCTW, SHGFI_ICON,
    SHGFI_LARGEICON, SHGFI_USEFILEATTRIBUTES,
};
use windows_sys::Win32::UI::WindowsAndMessaging::{
    DestroyIcon, GetIconInfo, ICONINFO, SW_SHOWNORMAL,
};

const DRIVE_REMOVABLE: u32 = 2;
const DRIVE_FIXED: u32 = 3;
const DRIVE_REMOTE: u32 = 4;
const DRIVE_CDROM: u32 = 5;

fn to_wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain(std::iter::once(0)).collect()
}

fn wide_to_string(buf: &[u16]) -> String {
    let end = buf.iter().position(|&c| c == 0).unwrap_or(buf.len());
    String::from_utf16_lossy(&buf[..end])
}

unsafe fn pwstr_to_string(p: *const u16) -> String {
    let mut len = 0usize;
    while *p.add(len) != 0 {
        len += 1;
    }
    String::from_utf16_lossy(std::slice::from_raw_parts(p, len))
}

// ---------------------------------------------------------------- icons

pub struct IconCache {
    map: HashMap<String, TextureHandle>,
}

impl IconCache {
    pub fn new() -> Self {
        Self {
            map: HashMap::new(),
        }
    }

    pub fn icon(
        &mut self,
        ctx: &egui::Context,
        is_dir: bool,
        ext: &str,
    ) -> Option<TextureHandle> {
        let key = if is_dir {
            "dir".to_string()
        } else {
            format!("ext:{ext}")
        };
        if let Some(t) = self.map.get(&key) {
            return Some(t.clone());
        }
        let (w, h, rgba) = icon_rgba(is_dir, ext)?;
        let img = egui::ColorImage::from_rgba_unmultiplied([w, h], &rgba);
        let tex = ctx.load_texture(key.clone(), img, egui::TextureOptions::LINEAR);
        self.map.insert(key, tex.clone());
        Some(tex)
    }

    pub fn icon_for_path(
        &mut self,
        ctx: &egui::Context,
        path: &Path,
        is_dir: bool,
    ) -> Option<TextureHandle> {
        let key = format!("p:{}", path.display());
        if let Some(t) = self.map.get(&key) {
            return Some(t.clone());
        }
        let (w, h, rgba) = icon_path_rgba(path, is_dir)?;
        let img = egui::ColorImage::from_rgba_unmultiplied([w, h], &rgba);
        let tex = ctx.load_texture(key.clone(), img, egui::TextureOptions::LINEAR);
        self.map.insert(key, tex.clone());
        Some(tex)
    }
}

fn icon_path_rgba(path: &Path, is_dir: bool) -> Option<(usize, usize, Vec<u8>)> {
    unsafe {
        let wide = to_wide(&path.to_string_lossy());
        let mut info: SHFILEINFOW = std::mem::zeroed();
        let flags = SHGFI_ICON | SHGFI_LARGEICON;
        let r = SHGetFileInfoW(
            wide.as_ptr(),
            0,
            &mut info,
            std::mem::size_of::<SHFILEINFOW>() as u32,
            flags,
        );
        if r == 0 || info.hIcon.is_null() {
            return icon_rgba(is_dir, "");
        }
        let hicon = info.hIcon;
        let result = hicon_to_rgba(hicon);
        DestroyIcon(hicon);
        result.or_else(|| icon_rgba(is_dir, ""))
    }
}

fn icon_rgba(is_dir: bool, ext: &str) -> Option<(usize, usize, Vec<u8>)> {
    unsafe {
        let attr = if is_dir {
            FILE_ATTRIBUTE_DIRECTORY
        } else {
            FILE_ATTRIBUTE_NORMAL
        };
        let name = if is_dir {
            "folder".to_string()
        } else if ext.is_empty() {
            "file".to_string()
        } else {
            format!("file.{ext}")
        };
        let wide = to_wide(&name);
        let mut info: SHFILEINFOW = std::mem::zeroed();
        let flags = SHGFI_ICON | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES;
        let r = SHGetFileInfoW(
            wide.as_ptr(),
            attr,
            &mut info,
            std::mem::size_of::<SHFILEINFOW>() as u32,
            flags,
        );
        if r == 0 || info.hIcon.is_null() {
            return None;
        }
        let hicon = info.hIcon;
        let result = hicon_to_rgba(hicon);
        DestroyIcon(hicon);
        result
    }
}

unsafe fn hicon_to_rgba(hicon: *mut c_void) -> Option<(usize, usize, Vec<u8>)> {
    let mut ii: ICONINFO = std::mem::zeroed();
    if GetIconInfo(hicon, &mut ii) == 0 {
        return None;
    }

    let mut bmp: BITMAP = std::mem::zeroed();
    let got = GetObjectW(
        ii.hbmColor as HGDIOBJ,
        std::mem::size_of::<BITMAP>() as i32,
        &mut bmp as *mut _ as *mut c_void,
    );

    let width = bmp.bmWidth as usize;
    let height = bmp.bmHeight as usize;
    if got == 0 || width == 0 || height == 0 {
        DeleteObject(ii.hbmColor as HGDIOBJ);
        DeleteObject(ii.hbmMask as HGDIOBJ);
        return None;
    }

    let hdc = GetDC(std::ptr::null_mut());
    let mut bi: BITMAPINFO = std::mem::zeroed();
    bi.bmiHeader.biSize = std::mem::size_of::<BITMAPINFOHEADER>() as u32;
    bi.bmiHeader.biWidth = width as i32;
    bi.bmiHeader.biHeight = -(height as i32);
    bi.bmiHeader.biPlanes = 1;
    bi.bmiHeader.biBitCount = 32;
    bi.bmiHeader.biCompression = 0;

    let mut buf = vec![0u8; width * height * 4];
    let ok = GetDIBits(
        hdc,
        ii.hbmColor,
        0,
        height as u32,
        buf.as_mut_ptr() as *mut c_void,
        &mut bi,
        DIB_RGB_COLORS,
    );
    ReleaseDC(std::ptr::null_mut(), hdc);
    DeleteObject(ii.hbmColor as HGDIOBJ);
    DeleteObject(ii.hbmMask as HGDIOBJ);

    if ok == 0 {
        return None;
    }

    let mut has_alpha = false;
    for px in buf.chunks_exact_mut(4) {
        px.swap(0, 2);
        if px[3] != 0 {
            has_alpha = true;
        }
    }
    if !has_alpha {
        for px in buf.chunks_exact_mut(4) {
            px[3] = 255;
        }
    }
    Some((width, height, buf))
}

// ---------------------------------------------------------------- known folders

#[derive(Clone)]
pub struct KnownFolder {
    pub label: &'static str,
    pub path: PathBuf,
}

const FOLDER_GUIDS: [(&str, GUID); 6] = [
    (
        "桌面",
        GUID {
            data1: 0xB4BFCC3A,
            data2: 0xDB2C,
            data3: 0x424C,
            data4: [0xB0, 0x29, 0x7F, 0xE9, 0x9A, 0x87, 0xC6, 0x41],
        },
    ),
    (
        "下载",
        GUID {
            data1: 0x374DE290,
            data2: 0x123F,
            data3: 0x4565,
            data4: [0x91, 0x64, 0x39, 0xC4, 0x92, 0x5E, 0x46, 0x7B],
        },
    ),
    (
        "文档",
        GUID {
            data1: 0xFDD39AD0,
            data2: 0x238F,
            data3: 0x46AF,
            data4: [0xAD, 0xB4, 0x6C, 0x85, 0x48, 0x03, 0x69, 0xC7],
        },
    ),
    (
        "图片",
        GUID {
            data1: 0x33E28130,
            data2: 0x4E1E,
            data3: 0x4676,
            data4: [0x83, 0x5A, 0x98, 0x39, 0x5C, 0x3B, 0xC3, 0xBB],
        },
    ),
    (
        "音乐",
        GUID {
            data1: 0x4BD8D571,
            data2: 0x6D19,
            data3: 0x48D3,
            data4: [0xBE, 0x97, 0x42, 0x22, 0x20, 0x08, 0x0E, 0x43],
        },
    ),
    (
        "视频",
        GUID {
            data1: 0x18989B1D,
            data2: 0x99B5,
            data3: 0x455B,
            data4: [0x84, 0x1C, 0xAB, 0x7C, 0x74, 0xE4, 0xDD, 0xFC],
        },
    ),
];

pub fn known_folders() -> Vec<KnownFolder> {
    let mut out = Vec::new();
    for (label, guid) in FOLDER_GUIDS.iter() {
        let mut p: *mut u16 = std::ptr::null_mut();
        let hr = unsafe {
            SHGetKnownFolderPath(guid, 0, std::ptr::null_mut::<c_void>() as HANDLE, &mut p)
        };
        if hr >= 0 && !p.is_null() {
            let s = unsafe { pwstr_to_string(p) };
            unsafe { CoTaskMemFree(p as *const c_void) };
            let path = PathBuf::from(s);
            if path.is_dir() {
                out.push(KnownFolder { label, path });
            }
        }
    }
    out
}

// ---------------------------------------------------------------- drives

#[derive(Clone)]
pub struct Drive {
    pub root: String,
    pub label: String,
    pub free: u64,
    pub total: u64,
}

pub fn drives() -> Vec<Drive> {
    let mut out = Vec::new();
    unsafe {
        let mut buf = vec![0u16; 2048];
        let n = GetLogicalDriveStringsW(buf.len() as u32 - 1, buf.as_mut_ptr());
        if n == 0 {
            return out;
        }
        let mut i = 0usize;
        while i < n as usize && buf[i] != 0 {
            let start = i;
            while i < buf.len() && buf[i] != 0 {
                i += 1;
            }
            let root = String::from_utf16_lossy(&buf[start..i]);
            i += 1;
            if root.is_empty() {
                continue;
            }
            let wide = to_wide(&root);
            let drive_type = GetDriveTypeW(wide.as_ptr());
            let kind = match drive_type {
                DRIVE_FIXED => "本地磁盘",
                DRIVE_REMOVABLE => "可移动磁盘",
                DRIVE_REMOTE => "网络驱动器",
                DRIVE_CDROM => "光盘驱动器",
                _ => "驱动器",
            };
            let mut name_buf = vec![0u16; 256];
            let mut fs_buf = vec![0u16; 64];
            let mut serial = 0u32;
            let mut max_comp = 0u32;
            let mut flags = 0u32;
            let ok = GetVolumeInformationW(
                wide.as_ptr(),
                name_buf.as_mut_ptr(),
                255,
                &mut serial,
                &mut max_comp,
                &mut flags,
                fs_buf.as_mut_ptr(),
                63,
            );
            let volume = if ok != 0 {
                wide_to_string(&name_buf)
            } else {
                String::new()
            };
            let mut free = 0u64;
            let mut total = 0u64;
            let mut total_free = 0u64;
            let _ = GetDiskFreeSpaceExW(wide.as_ptr(), &mut free, &mut total, &mut total_free);
            let letter = root.trim_end_matches('\\');
            let label = if volume.is_empty() {
                format!("{} ({})", kind, letter)
            } else {
                format!("{} ({})", volume, letter)
            };
            out.push(Drive {
                root,
                label,
                free,
                total,
            });
        }
    }
    out
}

pub fn disk_space(path: &Path) -> Option<(u64, u64)> {
    let mut p = path.to_path_buf();
    let mut tries = 0;
    while !p.exists() && tries < 64 {
        if !p.pop() {
            break;
        }
        tries += 1;
    }
    let wide = to_wide(&p.to_string_lossy());
    let mut free = 0u64;
    let mut total = 0u64;
    let mut total_free = 0u64;
    let ok = unsafe { GetDiskFreeSpaceExW(wide.as_ptr(), &mut free, &mut total, &mut total_free) };
    if ok != 0 {
        Some((free, total))
    } else {
        None
    }
}

// ---------------------------------------------------------------- shell actions

pub fn open_path(path: &Path) {
    let file = to_wide(&path.to_string_lossy());
    let op = to_wide("open");
    unsafe {
        ShellExecuteW(
            std::ptr::null_mut(),
            op.as_ptr(),
            file.as_ptr(),
            std::ptr::null(),
            std::ptr::null(),
            SW_SHOWNORMAL,
        );
    }
}

pub fn open_with(path: &Path) {
    let file = to_wide(&path.to_string_lossy());
    let op = to_wide("openas");
    unsafe {
        ShellExecuteW(
            std::ptr::null_mut(),
            op.as_ptr(),
            file.as_ptr(),
            std::ptr::null(),
            std::ptr::null(),
            SW_SHOWNORMAL,
        );
    }
}

pub fn show_properties(path: &Path) {
    let file = to_wide(&path.to_string_lossy());
    let op = to_wide("properties");
    unsafe {
        ShellExecuteW(
            std::ptr::null_mut(),
            op.as_ptr(),
            file.as_ptr(),
            std::ptr::null(),
            std::ptr::null(),
            SW_SHOWNORMAL,
        );
    }
}

pub fn recycle(paths: &[PathBuf]) -> bool {
    if paths.is_empty() {
        return true;
    }
    let mut from: Vec<u16> = Vec::new();
    for p in paths {
        from.extend(p.to_string_lossy().encode_utf16());
        from.push(0);
    }
    from.push(0);

    unsafe {
        let mut op: SHFILEOPSTRUCTW = std::mem::zeroed();
        op.wFunc = FO_DELETE;
        op.pFrom = from.as_ptr();
        op.fFlags = (FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI) as u16;
        let r = SHFileOperationW(&mut op);
        r == 0 && op.fAnyOperationsAborted == 0
    }
}
