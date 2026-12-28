use std::fs;
use std::path::Path;

use crate::tools::{run_tool, ToolPaths};

pub fn is_pdf_file(path: &Path) -> bool {
    path.extension()
        .and_then(|e| e.to_str())
        .is_some_and(|e| e.eq_ignore_ascii_case("pdf"))
}

pub fn build_qpdf_rebuild_args(input: &Path, output: &Path) -> Vec<String> {
    vec![
        "--empty".into(),
        "--pages".into(),
        input.to_string_lossy().to_string(),
        "--".into(),
        output.to_string_lossy().to_string(),
    ]
}

/// Reconstructs a PDF from its page tree via `qpdf` so superseded metadata
/// objects hidden by ExifTool's incremental update are physically shredded.
pub fn rebuild_pdf(tools: &ToolPaths, path: &Path) -> Result<String, String> {
    let Some(qpdf) = &tools.qpdf else {
        return Err("qpdf is not available; PDF left as ExifTool produced it".into());
    };

    let tmp = path.with_extension("wipeit-tmp.pdf");
    let args = build_qpdf_rebuild_args(path, &tmp);
    let out = run_tool(qpdf, &args)?;

    let valid = out.exit_code == 0
        && tmp.is_file()
        && fs::metadata(&tmp).map(|m| m.len() > 0).unwrap_or(false);

    if valid {
        fs::remove_file(path)
            .and_then(|_| fs::rename(&tmp, path))
            .map_err(|e| format!("Failed to replace rebuilt PDF: {e}"))?;
        Ok(format!(
            "{}: PDF rebuilt, superseded metadata objects discarded",
            path.display()
        ))
    } else {
        let _ = fs::remove_file(&tmp);
        let detail = out.combined();
        Err(format!(
            "{}: PDF rebuild failed, file left as ExifTool produced it{}",
            path.display(),
            if detail.is_empty() {
                String::new()
            } else {
                format!(" ({detail})")
            }
        ))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::PathBuf;

    #[test]
    fn builds_qpdf_page_tree_rebuild_args() {
        let args = build_qpdf_rebuild_args(&PathBuf::from("in.pdf"), &PathBuf::from("out.pdf"));
        assert_eq!(args, vec!["--empty", "--pages", "in.pdf", "--", "out.pdf"]);
    }
}
