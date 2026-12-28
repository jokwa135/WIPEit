use std::fs;
use std::path::PathBuf;

use crate::models::{CleanOptions, CleanPreset, CustomProfile, EncodeTier, OutputMode};

pub fn build_preset(preset: CleanPreset) -> CleanOptions {
    let mut options = CleanOptions::default();

    match preset {
        CleanPreset::Fast => {
            options.output = OutputMode::Copy;
            options.encode.tier = EncodeTier::Standard;
            options.encode.zoom_percent = 0.0;
            options.verify = false;
        }
        CleanPreset::Standard => {
            options.output = OutputMode::Copy;
            options.encode.tier = EncodeTier::Standard;
            options.encode.zoom_percent = 0.0;
            options.verify = true;
        }
        CleanPreset::Thorough => {
            options.output = OutputMode::Copy;
            options.encode.tier = EncodeTier::Deep;
            options.encode.zoom_percent = 1.0;
            options.normalize_encoder_fingerprints = true;
            options.filesystem.clear_all_alternate_streams = true;
            options.documents.rewrite_pdf = true;
            options.verify = true;
        }
        CleanPreset::Maximum => {
            options.output = OutputMode::Copy;
            options.encode.tier = EncodeTier::Maximum;
            options.encode.zoom_percent = 1.0;
            options.encode.restore_resolution = true;
            options.normalize_encoder_fingerprints = true;
            options.filesystem.clear_all_alternate_streams = true;
            options.documents.rewrite_pdf = true;
            options.verify = true;
        }
        CleanPreset::Custom => {}
    }

    options.apply_safety_interlock();
    options
}

fn profiles_file_path() -> Option<PathBuf> {
    directories::ProjectDirs::from("com", "jsxcreatives", "WIPEit")
        .map(|d| d.config_dir().join("profiles.json"))
}

pub fn load_custom_profiles() -> Vec<CustomProfile> {
    let Some(path) = profiles_file_path() else {
        return Vec::new();
    };
    let Ok(raw) = fs::read_to_string(path) else {
        return Vec::new();
    };
    serde_json::from_str(&raw).unwrap_or_default()
}

pub fn save_custom_profile(profile: CustomProfile) -> Result<Vec<CustomProfile>, String> {
    let path = profiles_file_path().ok_or_else(|| "Unable to resolve config directory".to_string())?;
    if let Some(parent) = path.parent() {
        fs::create_dir_all(parent).map_err(|e| e.to_string())?;
    }
    let mut existing = load_custom_profiles();
    if let Some(slot) = existing
        .iter_mut()
        .find(|p| p.name.eq_ignore_ascii_case(&profile.name))
    {
        *slot = profile;
    } else {
        existing.push(profile);
    }
    let json = serde_json::to_string_pretty(&existing).map_err(|e| e.to_string())?;
    fs::write(&path, json).map_err(|e| e.to_string())?;
    Ok(existing)
}

pub fn delete_custom_profile(name: &str) -> Result<Vec<CustomProfile>, String> {
    let path = profiles_file_path().ok_or_else(|| "Unable to resolve config directory".to_string())?;
    let mut existing = load_custom_profiles();
    existing.retain(|p| !p.name.eq_ignore_ascii_case(name));
    if let Some(parent) = path.parent() {
        fs::create_dir_all(parent).map_err(|e| e.to_string())?;
    }
    let json = serde_json::to_string_pretty(&existing).map_err(|e| e.to_string())?;
    fs::write(&path, json).map_err(|e| e.to_string())?;
    Ok(existing)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn preset_tiers_and_interlock() {
        let fast = build_preset(CleanPreset::Fast);
        assert_eq!(fast.encode.tier, EncodeTier::Standard);
        assert!(!fast.verify);

        let std = build_preset(CleanPreset::Standard);
        assert_eq!(std.encode.tier, EncodeTier::Standard);
        assert!(std.verify);
        assert_eq!(std.output, OutputMode::Copy);

        let thorough = build_preset(CleanPreset::Thorough);
        assert_eq!(thorough.encode.tier, EncodeTier::Deep);
        assert!(thorough.documents.rewrite_pdf);
        assert!(thorough.normalize_encoder_fingerprints);

        let max = build_preset(CleanPreset::Maximum);
        assert_eq!(max.encode.tier, EncodeTier::Maximum);
        assert!(max.encode.restore_resolution);

        let mut custom = build_preset(CleanPreset::Standard);
        custom.output = OutputMode::InPlace;
        custom.documents.remove_hidden_sheets = true;
        custom.apply_safety_interlock();
        assert_eq!(custom.output, OutputMode::Copy);
    }
}
