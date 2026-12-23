//! Native bridge to a DBK2JP. An operation opens the board only after parsing
//! and validating the whole plan. STOP on stdin is a software stop, not E-stop.
use dbk2jp_rs::{field::Field, job::{Job, PathOpts, Speed}, usb::Board};
use std::{env, fs, io::{self, BufRead}, sync::{Arc, atomic::{AtomicBool, Ordering}}, time::{Duration, Instant}};

#[derive(Debug)]
struct Plan { size: f64, frequency: f64, power: f64, speed: f64, paths: Vec<Vec<(f64, f64)>> }

fn parse_plan(text: &str) -> Result<Plan,String> {
    let mut lines = text.lines();
    if lines.next() != Some("LASERMARK 1") { return Err("Unsupported plan format".into()); }
    let field = lines.next().ok_or("Missing FIELD")?;
    let fields: Vec<_> = field.split_whitespace().collect();
    if fields.len()!=2 || fields[0]!="FIELD" { return Err("Expected FIELD".into()); }
    let size = fields[1].parse::<f64>().map_err(|_| "Invalid field size")?;
    let laser = lines.next().ok_or("Missing FIBER settings")?;
    let setting: Vec<_> = laser.split_whitespace().collect();
    if setting.len()!=4 || setting[0]!="FIBER" { return Err("Expected FIBER frequency power speed".into()); }
    let parse = |s: &str| s.parse::<f64>().map_err(|_| format!("Invalid number: {}",s));
    let (frequency,power,speed)=(parse(setting[1])?,parse(setting[2])?,parse(setting[3])?);
    if !size.is_finite() || size < 1.0 || size > 500.0 || !frequency.is_finite() ||
       !(1.0..=40.0).contains(&frequency) || !power.is_finite() || !(0.0..=100.0).contains(&power) ||
       !speed.is_finite() || !(1.0..=10000.0).contains(&speed) {
        return Err("Field or laser settings out of range".into());
    }
    let mut paths=Vec::new(); let mut total=0usize;
    for line in lines {
        let mut words=line.split_whitespace();
        if words.next()!=Some("PATH") { return Err("Expected PATH".into()); }
        let mut path=Vec::new();
        for pair in words {
            let (x,y)=pair.split_once(',').ok_or("Point must be X,Y")?;
            let (x,y)=(parse(x)?,parse(y)?);
            if !x.is_finite() || !y.is_finite() || x<0.0 || y<0.0 || x>size || y>size {
                return Err("Point outside calibrated field".into());
            }
            path.push((x,y));
        }
        if path.len()<2 { return Err("Path requires at least two points".into()); }
        total+=path.len();
        if total>50_000 || paths.len()>=1000 { return Err("Plan is too large".into()); }
        paths.push(path);
    }
    if paths.is_empty() { return Err("Plan has no paths".into()); }
    Ok(Plan { size, frequency, power, speed, paths })
}

fn run() -> Result<(),String> {
    let args: Vec<String> = env::args().skip(1).collect();
    let cmd=args.first().map(String::as_str).ok_or("Use probe, status, frame, mark or off")?;
    if cmd=="probe" {
        let devices=dbk2jp_rs::find_devices(false);
        if devices.is_empty() { return Err("No DBK2JP USB interface found (check Cypress driver and VID/PID).".into()); }
        for device in devices { println!("{}",device); }
        return Ok(());
    }
    if !["status","frame","mark","off"].contains(&cmd) { return Err("Unknown operation".into()); }
    let (field,plan)=if cmd=="frame" || cmd=="mark" {
        if args.len()!=3 { return Err("Expected markcfg0 and plan path".into()); }
        let f=Field::from_markcfg(&args[1])?;
        f.validate()?;
        if f.distor != (1.0,1.0) || f.horver != (1.0,1.0) || f.trapezoid != (1.0,1.0) {
            return Err("Unverified galvo distortion correction in markcfg0; refusing device output".into());
        }
        let p=parse_plan(&fs::read_to_string(&args[2]).map_err(|e|e.to_string())?)?;
        if (p.size-f.size_mm).abs()>0.001 { return Err("Plan field size differs from markcfg0".into()); }
        (Some(f),Some(p))
    } else { (None,None) };
    let board=Board::open(0).map_err(|e|e.to_string())?;
    let mut job=Job::new(board,"fiber",field)?;
    if cmd=="status" {
        let s=job.status().ok_or("No status reply")?;
        println!("Board replied ({} bytes); inputs {:?}; SGIN {:?}; unlocked {}",
            s.len(),job.inputs(),job.sgin(),job.unlocked());
        return Ok(());
    }
    if cmd=="off" { job.laser_off(); println!("Laser output off command sent"); return Ok(()); }
    let p=plan.unwrap();
    // Convert all points before any output goes to the board. The field applies
    // lens scale, axis swap and offset from the user's own markcfg0.
    let paths: Vec<Vec<(u16,u16)>>=p.paths.iter().map(|path| path.iter().map(|&(x,y)|
        job.mm(x-p.size/2.0,p.size/2.0-y,false)).collect::<Result<Vec<_>,_>>())
        .collect::<Result<Vec<_>,_>>()?;
    if !job.ensure_unlocked(2) { return Err("Board did not authenticate; no job sent".into()); }
    if job.sgin()!=Some(true) { return Err("Laser fault status unavailable or asserted; no job sent".into()); }
    let stop=Arc::new(AtomicBool::new(false));
    let signal=stop.clone();
    std::thread::spawn(move || {
        for line in io::stdin().lock().lines() {
            if let Ok(s)=line { if s.trim()=="STOP" { signal.store(true,Ordering::SeqCst); break; } }
        }
    });
    if cmd=="frame" {
        job.configure(None,None,None,None,Some(false),Some(false))?;
        if let Err(e)=job.red_light(true) {
            job.laser_off();
            return Err(e.to_string());
        }
        let frame_result=(|| -> Result<(),String> {
            for path in &paths {
                for &(x,y) in path {
                    if stop.load(Ordering::SeqCst) { return Err("Outline stopped".into()); }
                    job.jump(x,y,200,500).map_err(|e|e.to_string())?;
                    std::thread::sleep(Duration::from_millis(8));
                }
            }
            Ok(())
        })();
        job.laser_off();
        frame_result?;
        if !job.warnings.is_empty() { return Err(format!("Could not verify outputs off: {:?}",job.warnings)); }
        println!("Red outline finished");
    } else {
        job.configure(Some(p.frequency),Some(p.power),None,None,Some(true),Some(false))?;
        job.begin(paths[0][0],200).map_err(|e|e.to_string())?;
        for path in &paths {
            if stop.load(Ordering::SeqCst) { job.abort(); job.laser_off(); return Err("Mark stopped; serial unchanged".into()); }
            if job.sgin()!=Some(true) { job.abort(); job.laser_off(); return Err("Laser fault or no status; serial unchanged".into()); }
            job.path(path,None,Speed::MmPerSec(p.speed),PathOpts::default())?;
        }
        if stop.load(Ordering::SeqCst) { job.abort(); job.laser_off(); return Err("Mark stopped; serial unchanged".into()); }
        let started=Instant::now();
        loop {
            if stop.load(Ordering::SeqCst) { job.abort(); job.laser_off(); return Err("Mark stopped; serial unchanged".into()); }
            if job.busy()==Some(false) { break; }
            if started.elapsed()>Duration::from_secs(30) {
                job.abort(); job.laser_off();
                return Err("Completion could not be confirmed; serial unchanged".into());
            }
            std::thread::sleep(Duration::from_millis(20));
        }
        job.laser_off();
        if !job.warnings.is_empty() { return Err(format!("Driver warnings: {:?}; serial unchanged",job.warnings)); }
        println!("Mark queue drained; verify mark visually");
    }
    Ok(())
}

fn main() { if let Err(e)=run() { eprintln!("{}",e); std::process::exit(1); } }

#[cfg(test)] mod tests {
    use super::*;
    #[test] fn parse_valid() {
        let p=parse_plan("LASERMARK 1\nFIELD 100\nFIBER 30 10 300\nPATH 1,2 3,4\n").unwrap();
        assert_eq!(p.paths[0].len(),2);
    }
    #[test] fn reject_outside_field() {
        assert!(parse_plan("LASERMARK 1\nFIELD 100\nFIBER 30 10 300\nPATH 1,2 101,4\n").is_err());
    }
    #[test] fn reject_invalid_speed() {
        assert!(parse_plan("LASERMARK 1\nFIELD 100\nFIBER 30 10 0\nPATH 1,2 3,4\n").is_err());
    }
}
