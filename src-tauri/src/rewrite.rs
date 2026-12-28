use rand::Rng;

use crate::models::{RewriteMode, RewriteProfile};

const RANDOM_CAMERAS: &[(&str, &str, &str)] = &[
    ("Apple", "iPhone 13", "17.1"),
    ("Apple", "iPhone 14 Pro", "17.4"),
    ("Apple", "iPhone 15", "18.1"),
    ("samsung", "SM-G991B", "14"),
    ("Google", "Pixel 7", "14"),
    ("Google", "Pixel 8", "15"),
    ("Canon", "Canon EOS R6", "1.5.2"),
    ("SONY", "ILCE-7M3", "4.01"),
    ("NIKON CORPORATION", "NIKON Z 6", "1.40"),
    ("FUJIFILM", "X-T4", "1.41"),
];

const RANDOM_CITIES: &[(f64, f64)] = &[
    (40.7128, -74.0060),  // New York
    (51.5074, -0.1278),   // London
    (35.6762, 139.6503),  // Tokyo
    (-33.8688, 151.2093), // Sydney
    (48.8566, 2.3522),    // Paris
    (37.7749, -122.4194), // San Francisco
    (1.3521, 103.8198),   // Singapore
    (-23.5505, -46.6333), // Sao Paulo
];

const RANDOM_ARTISTS: &[&str] = &[
    "Alex Morgan",
    "Jordan Lee",
    "Sam Rivera",
    "Casey Kim",
    "Taylor Brooks",
    "Jamie Chen",
];

pub fn generic_profile() -> RewriteProfile {
    RewriteProfile {
        make: Some("Apple".to_string()),
        model: Some("iPhone 13".to_string()),
        software: Some("17.0".to_string()),
        date_time_exif: Some("2020:01:01 12:00:00".to_string()),
        gps_lat: None,
        gps_lon: None,
        artist: None,
        copyright: None,
    }
}

pub fn randomize_profile() -> RewriteProfile {
    let mut rng = rand::thread_rng();
    randomize_profile_with_rng(&mut rng)
}

pub fn randomize_profile_with_rng<R: Rng + ?Sized>(rng: &mut R) -> RewriteProfile {
    let (make, model, software) = RANDOM_CAMERAS[rng.gen_range(0..RANDOM_CAMERAS.len())];
    let (base_lat, base_lon) = RANDOM_CITIES[rng.gen_range(0..RANDOM_CITIES.len())];
    let artist = RANDOM_ARTISTS[rng.gen_range(0..RANDOM_ARTISTS.len())];

    let year = rng.gen_range(2019..=2025);
    let month = rng.gen_range(1..=12);
    let day = rng.gen_range(1..=28);
    let hour = rng.gen_range(0..24);
    let minute = rng.gen_range(0..60);
    let second = rng.gen_range(0..60);

    let lat = ((base_lat + (rng.gen::<f64>() - 0.5) * 0.04) * 10_000.0).round() / 10_000.0;
    let lon = ((base_lon + (rng.gen::<f64>() - 0.5) * 0.04) * 10_000.0).round() / 10_000.0;

    RewriteProfile {
        make: Some(make.to_string()),
        model: Some(model.to_string()),
        software: Some(software.to_string()),
        date_time_exif: Some(format!(
            "{year:04}:{month:02}:{day:02} {hour:02}:{minute:02}:{second:02}"
        )),
        gps_lat: Some(lat),
        gps_lon: Some(lon),
        artist: Some(artist.to_string()),
        copyright: None,
    }
}

pub fn resolve_profile(mode: RewriteMode, custom: Option<RewriteProfile>) -> RewriteProfile {
    match mode {
        RewriteMode::Generic => generic_profile(),
        RewriteMode::Randomize => randomize_profile(),
        RewriteMode::Custom => custom.unwrap_or_default(),
    }
}

/// Converts `"YYYY:MM:DD HH:MM:SS"` to `"YYYY-MM-DDTHH:MM:SS"`.
pub fn to_iso_date(exif: &str) -> String {
    let trimmed = exif.trim();
    if trimmed.len() < 19 || trimmed.as_bytes().get(10) != Some(&b' ') {
        return trimmed.to_string();
    }
    let date = trimmed[..10].replace(':', "-");
    let time = &trimmed[11..19];
    format!("{date}T{time}")
}

/// Formats coordinates in ISO 6709 string expected by QuickTime `location` atom.
pub fn location_iso6709(lat: f64, lon: f64) -> String {
    format!("{lat:+.4}{lon:+.4}/")
}

fn non_empty(opt: &Option<String>) -> Option<&str> {
    opt.as_deref().map(str::trim).filter(|s| !s.is_empty())
}

pub fn build_exiftool_rewrite_args(path: &str, profile: &RewriteProfile) -> Vec<String> {
    let mut args = vec![
        "-api".into(),
        "LargeFileSupport=1".into(),
        "-all=".into(),
        "-QuickTime:CreateDate=".into(),
        "-QuickTime:ModifyDate=".into(),
        "-TrackCreateDate=".into(),
        "-TrackModifyDate=".into(),
        "-MediaCreateDate=".into(),
        "-MediaModifyDate=".into(),
    ];

    if let Some(v) = non_empty(&profile.make) {
        args.push(format!("-Make={v}"));
    }
    if let Some(v) = non_empty(&profile.model) {
        args.push(format!("-Model={v}"));
    }
    if let Some(v) = non_empty(&profile.software) {
        args.push(format!("-Software={v}"));
    }
    if let Some(v) = non_empty(&profile.date_time_exif) {
        args.push(format!("-DateTimeOriginal={v}"));
        args.push(format!("-CreateDate={v}"));
        args.push(format!("-ModifyDate={v}"));
    }
    if let (Some(lat), Some(lon)) = (profile.gps_lat, profile.gps_lon) {
        args.push(format!("-GPSLatitude={}", lat.abs()));
        args.push(format!("-GPSLatitudeRef={}", if lat >= 0.0 { "N" } else { "S" }));
        args.push(format!("-GPSLongitude={}", lon.abs()));
        args.push(format!("-GPSLongitudeRef={}", if lon >= 0.0 { "E" } else { "W" }));
    }
    if let Some(v) = non_empty(&profile.artist) {
        args.push(format!("-Artist={v}"));
        args.push(format!("-XMP:Creator={v}"));
    }
    if let Some(v) = non_empty(&profile.copyright) {
        args.push(format!("-Copyright={v}"));
        args.push(format!("-XMP:Rights={v}"));
    }

    args.push("-overwrite_original".into());
    args.push(path.to_string());
    args
}

/// Appends `-metadata key=val` pairs shared by remux rewrite and re-encode tiers.
pub fn append_ffmpeg_metadata_args(args: &mut Vec<String>, profile: &RewriteProfile) {
    if let Some(v) = non_empty(&profile.make) {
        args.push("-metadata".into());
        args.push(format!("make={v}"));
    }
    if let Some(v) = non_empty(&profile.model) {
        args.push("-metadata".into());
        args.push(format!("model={v}"));
    }
    if let Some(v) = non_empty(&profile.software) {
        args.push("-metadata".into());
        args.push(format!("software={v}"));
    }
    if let Some(v) = non_empty(&profile.date_time_exif) {
        args.push("-metadata".into());
        args.push(format!("creation_time={}Z", to_iso_date(v)));
    }
    if let Some(v) = non_empty(&profile.artist) {
        args.push("-metadata".into());
        args.push(format!("artist={v}"));
    }
    if let Some(v) = non_empty(&profile.copyright) {
        args.push("-metadata".into());
        args.push(format!("copyright={v}"));
    }
    if let (Some(lat), Some(lon)) = (profile.gps_lat, profile.gps_lon) {
        args.push("-metadata".into());
        args.push(format!("location={}", location_iso6709(lat, lon)));
    }
}

pub fn build_ffmpeg_rewrite_remux_args(
    input_path: &str,
    output_path: &str,
    profile: &RewriteProfile,
    video_codec: Option<&str>,
) -> Vec<String> {
    let mut args = vec![
        "-hide_banner".into(),
        "-nostdin".into(),
        "-loglevel".into(),
        "error".into(),
        "-y".into(),
        "-i".into(),
        input_path.to_string(),
        "-map".into(),
        "0:V?".into(),
        "-map".into(),
        "0:a?".into(),
        "-map".into(),
        "0:s?".into(),
        "-map_metadata".into(),
        "-1".into(),
        "-map_chapters".into(),
        "-1".into(),
    ];

    append_ffmpeg_metadata_args(&mut args, profile);

    args.push("-c".into());
    args.push("copy".into());

    if video_codec == Some("h264") {
        args.push("-bsf:v".into());
        args.push("filter_units=remove_types=6".into());
    }

    // use_metadata_tags routes make/model/software into the QuickTime keys atom.
    args.extend([
        "-movflags".into(),
        "use_metadata_tags".into(),
        "-fflags".into(),
        "+bitexact".into(),
        "-flags:v".into(),
        "+bitexact".into(),
        "-flags:a".into(),
        "+bitexact".into(),
        output_path.to_string(),
    ]);
    args
}

#[cfg(test)]
mod tests {
    use super::*;
    use rand::rngs::StdRng;
    use rand::SeedableRng;

    #[test]
    fn iso_date_and_location_formatting() {
        assert_eq!(to_iso_date("2024:07:15 09:30:45"), "2024-07-15T09:30:45");
        assert_eq!(location_iso6709(40.7128, -74.0060), "+40.7128-74.0060/");
        assert_eq!(location_iso6709(-33.8688, 151.2093), "-33.8688+151.2093/");
    }

    #[test]
    fn exiftool_rewrite_includes_gps_refs_and_camera() {
        let mut p = generic_profile();
        p.gps_lat = Some(-33.8688);
        p.gps_lon = Some(151.2093);
        p.artist = Some("Sam Rivera".into());
        p.copyright = Some("2026 Studio".into());

        let args = build_exiftool_rewrite_args("photo.jpg", &p);
        assert!(args.contains(&"-Make=Apple".to_string()));
        assert!(args.contains(&"-Model=iPhone 13".to_string()));
        assert!(args.contains(&"-GPSLatitudeRef=S".to_string()));
        assert!(args.contains(&"-GPSLongitudeRef=E".to_string()));
        assert!(args.contains(&"-XMP:Creator=Sam Rivera".to_string()));
        assert!(args.contains(&"-XMP:Rights=2026 Studio".to_string()));
    }

    #[test]
    fn ffmpeg_rewrite_sets_quicktime_keys_and_sei_only_for_h264() {
        let p = generic_profile();
        let h264 = build_ffmpeg_rewrite_remux_args("in.mp4", "out.mp4", &p, Some("h264"));
        assert!(h264.contains(&"use_metadata_tags".to_string()));
        assert!(h264.contains(&"filter_units=remove_types=6".to_string()));
        assert!(h264.contains(&"make=Apple".to_string()));

        let hevc = build_ffmpeg_rewrite_remux_args("in.mp4", "out.mp4", &p, Some("hevc"));
        assert!(!hevc.contains(&"filter_units=remove_types=6".to_string()));
    }

    #[test]
    fn randomize_profile_populates_valid_fields() {
        let mut rng = StdRng::seed_from_u64(42);
        let p = randomize_profile_with_rng(&mut rng);
        assert!(p.make.is_some());
        assert!(p.model.is_some());
        assert!(p.gps_lat.is_some());
        assert!(p.gps_lon.is_some());
        assert!(p.date_time_exif.as_deref().unwrap().len() == 19);
    }
}
