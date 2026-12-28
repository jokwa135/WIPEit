#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

fn main() {
    let args: Vec<String> = std::env::args().skip(1).collect();
    if args
        .iter()
        .any(|a| matches!(a.as_str(), "--cli" | "--inspect" | "--version" | "-V" | "--help" | "-h"))
    {
        #[cfg(windows)]
        unsafe {
            windows_sys::Win32::System::Console::AttachConsole(
                windows_sys::Win32::System::Console::ATTACH_PARENT_PROCESS,
            );
        }
        let code = wipeit_lib::cli::run_cli(&args);
        std::process::exit(code);
    }

    wipeit_lib::run();
}
