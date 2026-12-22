//! Replaces small JSON files in one step, so a game reading one never sees half of it.

use std::{
    fs, io,
    path::Path,
    thread::sleep,
    time::{Duration, Instant},
};

/// Writes `bytes` over `target`. A game or a virus scanner may hold the file open for a moment, so a
/// refused replace is tried again until `patience` runs out.
pub fn replace(target: &Path, bytes: &[u8], patience: Duration) -> io::Result<()> {
    if let Some(dir) = target.parent() {
        fs::create_dir_all(dir)?;
    }
    let temp = target.with_extension("json.new");
    fs::write(&temp, bytes)?;
    let deadline = Instant::now() + patience;
    loop {
        match fs::rename(&temp, target) {
            Ok(()) => return Ok(()),
            Err(e) if is_sharing_violation(&e) && Instant::now() < deadline => sleep(Duration::from_millis(20)),
            Err(e) => {
                let _ = fs::remove_file(&temp);
                return Err(e);
            }
        }
    }
}

/// `replace` for settings and run files, which are saved while someone waits for the launcher.
pub fn save_json<T: serde::Serialize>(target: &Path, value: &T) -> io::Result<()> {
    replace(target, &serde_json::to_vec_pretty(value)?, Duration::from_millis(200))
}

fn is_sharing_violation(e: &io::Error) -> bool {
    e.kind() == io::ErrorKind::PermissionDenied || e.raw_os_error() == Some(32)
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::os::windows::fs::OpenOptionsExt;

    #[test]
    fn waits_for_a_reader_and_gives_up_cleanly() {
        let temp = tempfile::tempdir().unwrap();
        let path = temp.path().join("run.json");
        fs::write(&path, "old").unwrap();

        let held = fs::OpenOptions::new().read(true).share_mode(0).open(&path).unwrap();
        assert!(replace(&path, b"new", Duration::from_millis(40)).is_err());
        assert!(!temp.path().join("run.json.new").exists());

        let release = std::thread::spawn(move || {
            sleep(Duration::from_millis(60));
            drop(held);
        });
        replace(&path, b"new", Duration::from_secs(5)).unwrap();
        release.join().unwrap();
        assert_eq!(fs::read(&path).unwrap(), b"new");
    }
}
