use std::fs;
use std::path::PathBuf;
use std::sync::atomic::AtomicBool;
use std::sync::Arc;

use crate::cleaner::run_batch;
use crate::inspector::inspect_file;
use crate::isleit::IsleItClient;
use crate::models::{CleanPreset, OutputMode, RewriteMode};
use crate::profiles::build_preset;
use crate::rewrite::resolve_profile;
use crate::tools::ToolPaths;
use crate::verifier::{export_report_json, export_report_markdown};

pub fn run_cli(args: &[String]) -> i32 {
    if args.iter().any(|a| a == "--version" || a == "-V") {
        println!("WIPEit {}", env!("CARGO_PKG_VERSION"));
        return 0;
    }
    if args.iter().any(|a| a == "--help" || a == "-h") {
        print_help();
        return 0;
    }

    let mut preset = CleanPreset::Standard;
    let mut output_override: Option<OutputMode> = None;
    let mut inspect_only = false;
    let mut json_stdout = false;
    let mut rewrite_mode: Option<RewriteMode> = None;
    let mut report_path: Option<PathBuf> = None;
    let mut inputs: Vec<PathBuf> = Vec::new();

    let mut i = 0;
    while i < args.len() {
        match args[i].as_str() {
            "--cli" => {}
            "--inspect" => inspect_only = true,
            "--json" => json_stdout = true,
            "--in-place" => output_override = Some(OutputMode::InPlace),
            "--copy" => output_override = Some(OutputMode::Copy),
            "--preset" => {
                i += 1;
                if let Some(val) = args.get(i) {
                    preset = match val.to_ascii_lowercase().as_str() {
                        "fast" => CleanPreset::Fast,
                        "standard" => CleanPreset::Standard,
                        "thorough" => CleanPreset::Thorough,
                        "maximum" | "max" => CleanPreset::Maximum,
                        _ => {
                            eprintln!("Unknown preset: {val}");
                            return 2;
                        }
                    };
                }
            }
            "--rewrite" => {
                i += 1;
                if let Some(val) = args.get(i) {
                    rewrite_mode = match val.to_ascii_lowercase().as_str() {
                        "generic" => Some(RewriteMode::Generic),
                        "random" | "randomize" => Some(RewriteMode::Randomize),
                        _ => {
                            eprintln!("Unknown rewrite mode: {val}");
                            return 2;
                        }
                    };
                }
            }
            "--report" => {
                i += 1;
                if let Some(val) = args.get(i) {
                    report_path = Some(PathBuf::from(val));
                }
            }
            flag if flag.starts_with('-') => {
                eprintln!("Unknown flag: {flag}");
                return 2;
            }
            path => inputs.push(PathBuf::from(path)),
        }
        i += 1;
    }

    if inputs.is_empty() {
        eprintln!("No input files or folders provided. Run with --help for usage.");
        return 2;
    }

    let tools = ToolPaths::discover();

    if inspect_only {
        let mut reports = Vec::new();
        for p in &inputs {
            match inspect_file(&tools, p) {
                Ok(rep) => reports.push(rep),
                Err(e) => {
                    eprintln!("Error inspecting {}: {e}", p.display());
                    return 1;
                }
            }
        }
        if json_stdout {
            println!("{}", serde_json::to_string_pretty(&reports).unwrap_or_default());
        } else {
            for r in &reports {
                println!(
                    "{} [{}] — Risk: {}/100 ({:?}), {} tags",
                    r.file_name, r.file_kind, r.risk_score, r.risk_level, r.tag_count
                );
                for f in &r.fields {
                    println!("  [{:?}] {}:{} = {}", f.category, f.group, f.name, f.value);
                }
            }
        }
        return 0;
    }

    let mut options = build_preset(preset);
    if let Some(out) = output_override {
        options.output = out;
    }
    if let Some(mode) = rewrite_mode {
        options.profile = Some(resolve_profile(mode, None));
    }
    options.apply_safety_interlock();

    let cancel = Arc::new(AtomicBool::new(false));
    let isleit = IsleItClient::new();
    let summary = run_batch(&tools, &inputs, &options, cancel, Some(&isleit), |_| {});

    if let Some(rp) = report_path {
        let content = if rp
            .extension()
            .and_then(|e| e.to_str())
            .is_some_and(|e| e.eq_ignore_ascii_case("md"))
        {
            export_report_markdown(&summary.results)
        } else {
            export_report_json(&summary.results).unwrap_or_default()
        };
        if let Err(e) = fs::write(&rp, content) {
            eprintln!("Failed to write report {}: {e}", rp.display());
        }
    }

    if json_stdout {
        println!("{}", serde_json::to_string_pretty(&summary).unwrap_or_default());
    } else {
        println!(
            "WIPEit: {}/{} succeeded · {} tags removed",
            summary.succeeded, summary.total_files, summary.total_tags_removed
        );
        for r in &summary.results {
            let mark = if r.succeeded { "OK" } else { "FAIL" };
            println!("  [{mark}] {} -> {}", r.file_name, r.output_path);
        }
    }

    if summary.failed == 0 {
        0
    } else {
        1
    }
}

fn print_help() {
    println!(
        "WIPEit {} — Local metadata & forensic cleaner\n\n\
USAGE:\n\
  wipeit --cli <paths...> [OPTIONS]\n\n\
OPTIONS:\n\
  --preset <fast|standard|thorough|maximum>  Cleaning preset (default: standard)\n\
  --copy                                     Write cleaned copies beside originals\n\
  --in-place                                 Modify originals in place\n\
  --rewrite <generic|random>                 Stamp decoy metadata instead of blanking\n\
  --inspect                                  Inspect metadata & risk score without modifying\n\
  --report <file.json|file.md>               Export verification report\n\
  --json                                     Emit JSON to stdout\n\
  -V, --version                              Print version\n\
  -h, --help                                 Print help",
        env!("CARGO_PKG_VERSION")
    );
}
