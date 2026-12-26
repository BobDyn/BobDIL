"""Compatibility entry point for the 2019 endurance drawing."""

if __package__:
    from . import import_michigan as importer
else:
    import import_michigan as importer

source = importer.PLANS[2019]["source"]


def extract(pdf, here):
    return importer.extract(pdf, here, 2019)


if __name__ == "__main__":
    importer.main(2019)
