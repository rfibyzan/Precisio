use super::RandomSource;

/// A small generator (SplitMix64) for the variation between clicks. Not for secrets.
#[derive(Clone, Debug)]
pub struct Random(u64);

impl Random {
    pub fn from_seed(seed: u64) -> Random {
        Random(seed)
    }

    fn next_bits(&mut self) -> u64 {
        self.0 = self.0.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut bits = self.0;
        bits = (bits ^ bits >> 30).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        bits = (bits ^ bits >> 27).wrapping_mul(0x94D0_49BB_1331_11EB);
        bits ^ bits >> 31
    }
}

impl RandomSource for Random {
    fn next(&mut self) -> f64 {
        // The 53 bits an f64 holds exactly.
        (self.next_bits() >> 11) as f64 / (1u64 << 53) as f64
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn it_gives_the_numbers_of_the_published_generator() {
        let mut random = Random::from_seed(1234567);
        let expected = [6457827717110365317, 3203168211198807973, 9817491932198370423, 4593380528125082431];
        assert_eq!([(); 4].map(|()| random.next_bits()), expected);
    }

    #[test]
    fn values_fill_the_range_from_0_to_1_evenly() {
        let mut random = Random::from_seed(1);
        let mut tenths = [0; 10];
        for _ in 0..100_000 {
            let value = random.next();
            assert!((0.0..1.0).contains(&value), "{value}");
            tenths[(value * 10.0) as usize] += 1;
        }

        assert!(tenths.iter().all(|&count| (9_500..10_500).contains(&count)), "{tenths:?}");
    }
}
